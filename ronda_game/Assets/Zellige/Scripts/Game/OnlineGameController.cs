using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zellige.App;
using Zellige.Core;
using Zellige.Online;
using Zellige.Online.Protocol;
using Zellige.UI;

namespace Zellige.Game
{
    /// <summary>
    /// Runs the match screen for an online match. It takes the server's messages from the session in
    /// order, one at a time, animates them, and offers the player only what the server's options
    /// list. It never uses the offline rules engine and records no local statistics.
    /// </summary>
    public sealed class OnlineGameController : MonoBehaviour, IBackHandler
    {
        private readonly OnlineMatchModel model = new OnlineMatchModel();
        private OnlineSession session;
        private GameScreen screen;
        private bool busy;
        private bool resultShown;
        private string notice;
        private float noticeUntil;
        private float autoPlayAt;

        public OnlineMatchModel Model => model;
        public GameScreen Screen => screen;
        public bool IsBusy => busy;
        public bool IsResultShown => resultShown;

        private void Start()
        {
            session = OnlineService.Current;
            screen = FindObjectOfType<GameScreen>();
            if (session == null || screen == null)
            {
                Debug.LogError("Zellige online: no session or no match screen.");
                SceneNavigator.OpenLobby();
                return;
            }

            screen.AddNavigationElements();
            screen.CardClicked += OnCardClicked;
            screen.BackgroundClicked += () => screen.Select(null, new List<Card>());
            screen.AnnounceClicked += OnAnnounceClicked;
            screen.LobbyClicked += ReturnToLobby;
            screen.LeaveDialog.Confirmed += ReturnToLobby;
            foreach (BackButtonRouter router in FindObjectsOfType<BackButtonRouter>()) router.SetHandler(this);

            screen.ResetAll();
            screen.ConfigureOnline(session.DisplayName, "Opponent");
            StartCoroutine(Pump());
        }

        public void HandleBack()
        {
            ConfirmDialog leave = screen.LeaveDialog;
            if (leave.IsOpen) leave.Cancel();
            else if (resultShown || session.Phase == SessionPhase.Ended) ReturnToLobby();
            else
            {
                // The server does not wait for this question, so neither does the screen: undo the
                // dialog's pause. When it closes it restores this same time scale.
                float running = Time.timeScale;
                leave.Open();
                Time.timeScale = running;
            }
        }

        private void ReturnToLobby()
        {
            StopAllCoroutines();
            OnlineService.EndSession();
            SceneNavigator.OpenLobby();
        }

        // ---------- Server messages ----------

        private IEnumerator Pump()
        {
            while (true)
            {
                if (session.Inbox.Count == 0)
                {
                    yield return null;
                    continue;
                }

                ServerMessage message = session.Inbox.Dequeue();
                busy = true;
                switch (message.Body)
                {
                    case MatchSnapshotMsg snapshot:
                        Load(snapshot);
                        break;
                    case MatchEventsMsg events:
                        yield return PlayEvents(events);
                        break;
                    case TurnOptionsMsg options:
                        model.Apply(options);
                        break;
                    case CommandResultMsg result:
                        OnCommandResult(result);
                        break;
                    case MatchFinishedMsg finished:
                        yield return new WaitForSeconds(0.5f);
                        ShowResult(finished);
                        break;
                    case PresenceMsg presence when presence.status == "left" && !resultShown:
                        Notice("Your opponent left.");
                        break;
                    case null when message.Type == ServerMessage.Closed:
                        OnClosed();
                        break;
                }
                busy = false;
                Refresh();
            }
        }

        private void Load(MatchSnapshotMsg snapshot)
        {
            model.Load(snapshot);
            screen.ConfigureOnline(Name(model.Seat), Name(model.OpponentSeat));
            if (resultShown) return;
            Render();
            if (snapshot.result != null) ShowResult(snapshot.result);
        }

        private string Name(int serverSeat)
        {
            string name = model.Names[serverSeat];
            if (string.IsNullOrEmpty(name)) name = serverSeat == model.Seat ? session.DisplayName : "Opponent";
            // Two players with the same name: mark the opponent so the texts stay readable.
            if (serverSeat != model.Seat && name == model.Names[model.Seat]) name += " (2)";
            return name;
        }

        private void Render()
        {
            screen.RenderOnlineState(Cards(model.Hand), model.HandCounts[model.OpponentSeat], Cards(model.Table),
                ByView(model.PileCounts), ByView(model.Scores), View(model.Dealer), model.StockCount, View(model.CurrentPlayer));
        }

        private IEnumerator PlayEvents(MatchEventsMsg batch)
        {
            BatchCheck check = model.Check(batch, out int first);
            if (check == BatchCheck.Gap) session.RequestResync();
            if (check != BatchCheck.Apply) yield break;

            screen.SetAnnounceButton(null);
            screen.SetStatus("");
            bool outOfStep = false;
            for (int i = first; i < batch.events.Count; i++)
            {
                GameEventDto e = batch.events[i];
                model.Apply(e);
                if (outOfStep) continue;
                IEnumerator animation = Animate(e, out bool failed);
                if (failed)
                {
                    // The screen is redrawn from the model, and the server is asked for the truth.
                    outOfStep = true;
                    continue;
                }
                if (animation != null) yield return animation;
            }
            if (outOfStep)
            {
                Debug.LogWarning("Zellige online: the screen fell out of step; redrawing and resyncing.");
                Render();
                session.RequestResync();
            }
        }

        private IEnumerator Animate(GameEventDto e, out bool failed)
        {
            failed = false;
            switch (e)
            {
                case DeckStartedDto d:
                    return screen.PlayDeckStarted(new DeckStartedEvent { DeckRound = d.deckRound, Dealer = View(d.dealer) });
                case DealStartedDto d:
                    return screen.PlayOnlineDeal(Cards(d.yourHand), d.handCounts[model.OpponentSeat], d.stockRemaining);
                case TurnStartedDto t:
                    screen.SetActiveSeat(View(t.seat));
                    return null;
                case CardPlayedDto p:
                    IEnumerator play = screen.PlayOnlineCardPlayed(View(p.seat), CardOf(p.card), Cards(p.captured));
                    failed = play == null;
                    return play;
                case AnnouncementsResolvedDto a:
                    return screen.PlayAnnouncements(new AnnouncementsResolvedEvent
                    {
                        Winner = a.winner < 0 ? -1 : View(a.winner),
                        Announcements = a.announcements.Select(x => new Announcement
                        { Seat = View(x.seat), Rank = x.rank, IsTringla = x.isTringla, Value = x.value, Count = x.count }).ToList()
                    });
                case ScoreAwardedDto s:
                    if (!Enum.TryParse(s.reason, out ScoreReason reason))
                    {
                        failed = true;
                        return null;
                    }
                    return screen.PlayScore(new ScoreAwardedEvent
                    { Seat = View(s.seat), Points = s.points, Requested = s.requested, Reason = reason, NewScore = s.newScore });
                case DeckTalliedDto t:
                    List<Card> leftover = Cards(t.leftover);
                    if (!screen.CanSweep(leftover))
                    {
                        failed = true;
                        return null;
                    }
                    return screen.PlayTally(new DeckTalliedEvent
                    {
                        Leftover = leftover,
                        LeftoverTo = t.leftoverTo < 0 ? -1 : View(t.leftoverTo),
                        LastCapturer = t.lastCapturer < 0 ? -1 : View(t.lastCapturer),
                        PileCounts = ByView(t.pileCounts),
                        Dealer = View(t.dealer)
                    });
                case MatchEndedDto _:
                    screen.SetActiveSeat(-1);   // the result screen follows match_finished
                    return null;
                default:
                    return null;
            }
        }

        private void OnCommandResult(CommandResultMsg result)
        {
            if (result.ok)
            {
                if (result.@sealed != null)
                {
                    string kind = result.@sealed.kind == "tringla" ? "Tringla" : "Ronda";
                    Notice(kind + " of " + result.@sealed.rank + "s sealed: it is revealed once both players have played a card");
                }
                return;
            }
            if (result.code == "RATE_LIMITED" || resultShown) return;
            // The options shown were wrong or stale: get the server's current position.
            Notice("The server did not accept that move.");
            session.RequestResync();
        }

        private void ShowResult(MatchFinishedMsg finished)
        {
            if (resultShown) return;
            resultShown = true;
            if (screen.LeaveDialog.IsOpen) screen.LeaveDialog.Cancel();

            if (!finished.IsNormal)
            {
                screen.ShowOnlineResult("MATCH ENDED", "The match was abandoned. No result.", null);
                return;
            }
            int[] scores = ByView(finished.scores);
            bool won = finished.winnerSeat == model.Seat;
            screen.ShowOnlineResult(won ? "VICTORY" : "DEFEAT",
                screen.DisplayNameOf(0) + " " + scores[0] + "   –   " + scores[1] + " " + screen.DisplayNameOf(1), won);
            Debug.Log("Zellige online: match finished, seat " + model.Seat + ", scores " + finished.scores[0] + "/" + finished.scores[1] +
                      ", winner seat " + finished.winnerSeat + ", events " + finished.finalEventSeq);
        }

        private void OnClosed()
        {
            if (resultShown) return;   // the normal close at the end of the 30 s linger
            resultShown = true;
            if (screen.LeaveDialog.IsOpen) screen.LeaveDialog.Cancel();
            bool lost = session.EndReason == EndReason.ConnectionLost;
            screen.ShowOnlineResult(lost ? "CONNECTION LOST" : "MATCH ENDED",
                lost ? "This match cannot be rejoined." : "The server closed the match. No result.", null);
        }

        // ---------- Player input ----------

        private bool CanAct => !busy && !resultShown && model.Loaded && session.Phase == SessionPhase.InRoom
                               && session.Inbox.Count == 0 && !session.HasPendingCommand;

        private void OnCardClicked(CardView view)
        {
            if (!CanAct || !screen.IsInHumanHand(view) || !model.LegalCards.Contains(view.Card.Id)) return;
            if (screen.Selected == view)
            {
                Play(view.Card.Id);
                return;
            }
            // The preview is the server's, not computed here.
            var preview = new List<Card>();
            if (model.CapturePreviews.TryGetValue(view.Card.Id, out int[] ids))
            {
                preview = Cards(ids).Where(card => screen.ViewOf(card) != null).ToList();
            }
            screen.Select(view, preview);
        }

        private void Play(int cardId)
        {
            if (!session.PlayCard(cardId)) return;
            model.ClearOptions();   // one use only; the server sends the next options
            screen.SetAnnounceButton(null);
        }

        private void OnAnnounceClicked()
        {
            if (!CanAct || model.AnnounceableRanks.Count == 0) return;
            int rank = model.AnnounceableRanks[0];
            if (session.Announce(rank)) model.AnnounceableRanks.Remove(rank);
            Refresh();
        }

        // ---------- Prompt ----------

        private void Notice(string text)
        {
            notice = text;
            noticeUntil = Time.unscaledTime + 4f;
        }

        private void Refresh()
        {
            if (resultShown || !model.Loaded) return;
            screen.SetAnnounceButton(model.AnnounceableRanks.Count > 0 ? "ANNOUNCE " + model.AnnounceableRanks[0] + "s" : null);
            if (notice != null && Time.unscaledTime < noticeUntil) screen.SetStatus(notice);
            else if (model.IsMyTurn) screen.SetStatus("Tap a card to see what it takes, tap it again to play it");
            else screen.SetStatus("Waiting for " + screen.DisplayNameOf(GameScreen.OpponentSeat) + "...");
        }

        private void Update()
        {
            if (session == null || !OnlineService.Config.autoPlay) return;
            // Development builds only (see OnlineConfig): plays the first option the server offers.
            if (!CanAct || (model.AnnounceableRanks.Count == 0 && model.LegalCards.Count == 0))
            {
                autoPlayAt = Time.unscaledTime + 0.8f;
                return;
            }
            if (Time.unscaledTime < autoPlayAt) return;
            autoPlayAt = Time.unscaledTime + 0.8f;
            if (model.AnnounceableRanks.Count > 0) OnAnnounceClicked();
            else Play(model.LegalCards[0]);
        }

        // ---------- Mapping ----------

        /// <summary>Server seat → view seat (this player is always at the bottom).</summary>
        private int View(int serverSeat) => serverSeat < 0 ? -1 : serverSeat == model.Seat ? GameScreen.HumanSeat : GameScreen.OpponentSeat;

        private int[] ByView(int[] bySeat) => new[] { bySeat[model.Seat], bySeat[model.OpponentSeat] };

        /// <summary>Card ids are suit × 10 + rank index (contract §6.3), the same as <see cref="Card.Id"/>.</summary>
        public static Card CardOf(int id) => new Card((Suit)(id / 10), Ranks.All[id % 10]);

        private static List<Card> Cards(IEnumerable<int> ids) => ids.Select(CardOf).ToList();
    }
}
