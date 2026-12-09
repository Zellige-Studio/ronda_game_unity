using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Zellige.App;
using Zellige.Core;

namespace Zellige.UI
{
    /// <summary>
    /// Additions for online matches. Seats here are VIEW seats: 0 (<see cref="HumanSeat"/>) is this
    /// player at the bottom, 1 is the opponent, whose cards are unknown until played. Everything
    /// shown comes from the server; nothing is decided here. Offline matches never call this.
    /// </summary>
    public sealed partial class GameScreen
    {
        private string[] onlineNames;
        private string opponentRole = "COMPUTER";
        private string opponentActiveRole = "THINKING...";

        private string NameOf(int viewSeat) => onlineNames != null ? onlineNames[viewSeat] : PlayerNames[viewSeat];

        /// <summary>The name shown for a view seat.</summary>
        public string DisplayNameOf(int viewSeat) => NameOf(viewSeat);

        public string StatusText => hintLabel.text;
        public bool IsAnnounceShown => announceButton.gameObject.activeSelf;
        public int HandCount(int viewSeat) => hands[viewSeat].Count;
        public int TableCount => tableCards.Count;
        public bool IsInHumanHand(CardView view) => hands[HumanSeat].Contains(view);
        public CardView ViewOf(Card card) => views.TryGetValue(card, out CardView view) ? view : null;

        /// <summary>Names the players, spells out the target and hides what only makes sense against the computer.</summary>
        public void ConfigureOnline(string myName, string opponentName)
        {
            // Names come from other players: never let them be read as rich text.
            myName = Plain(myName);
            opponentName = Plain(opponentName);
            onlineNames = new[] { myName, opponentName };
            opponentRole = "OPPONENT";
            opponentActiveRole = "PLAYING...";
            for (int seat = 0; seat < 2; seat++)
            {
                SetNameLabel(panels[seat].TurnRing.transform.parent.Find("Name"), onlineNames[seat]);
                SetNameLabel(scoreLabels[seat].transform.parent.parent.Find("Name " + seat), onlineNames[seat]);
            }
            SetTargetLabel(scoreLabels[HumanSeat].transform.parent.parent.Find("Target"));
            newGameButton.gameObject.SetActive(false);
            playAgainButton.gameObject.SetActive(false);
            if (lobbyButton != null)
            {
                var rect = (RectTransform)lobbyButton.transform;
                rect.anchoredPosition = new Vector2(0f, rect.anchoredPosition.y);
            }
        }

        private static string Plain(string name) => (name ?? "").Replace("<", "").Replace(">", "");

        /// <summary>The scoreboard's target line, in the style of its other captions.</summary>
        private static void SetTargetLabel(Transform label)
        {
            if (label == null) return;
            var tmp = label.GetComponent<TextMeshProUGUI>();
            tmp.characterSpacing = 6f;
            LocalizedText.Attach(tmp, TextKeys.OnlineTarget);
        }

        private static void SetNameLabel(Transform label, string text)
        {
            if (label == null) return;
            var tmp = label.GetComponent<TextMeshProUGUI>();
            if (!tmp.enableAutoSizing)   // once: the maximum is the authored size
            {
                tmp.fontSizeMax = tmp.fontSize;
                tmp.fontSizeMin = 16f;
                tmp.enableAutoSizing = true;
                tmp.enableWordWrapping = false;
                tmp.overflowMode = TextOverflowModes.Ellipsis;
            }
            tmp.text = text;
        }

        /// <summary>Draws a whole position at once (from a snapshot).</summary>
        public void RenderOnlineState(IReadOnlyList<Card> myHand, int opponentCount, IReadOnlyList<Card> table,
            int[] captured, int[] scores, int dealerSeat, int stockCount, int activeSeat)
        {
            ResetAll();
            foreach (Card card in myHand) Place(CreateCard(card), HumanSeat, true);
            for (int i = 0; i < opponentCount; i++) Place(CreateHiddenCard(), OpponentSeat, false);
            foreach (Card card in table)
            {
                CardView view = CreateCard(card);
                view.SetFaceUp(true);
                views[card] = view;
                tableCards.Add(view);
            }
            for (int seat = 0; seat < 2; seat++)
            {
                panels[seat].CapturedCount = captured[seat];
                panels[seat].DealerChip.SetActive(seat == dealerSeat);
                scoreLabels[seat].text = scores[seat].ToString();
            }
            RefreshCaptured();
            SetDeckCount(stockCount);
            SetActiveSeat(activeSeat);
            Canvas.ForceUpdateCanvases();
            LayoutTable(0f);
            LayoutHand(HumanSeat, 0f);
            LayoutHand(OpponentSeat, 0f);
        }

        private void Place(CardView view, int seat, bool faceUp)
        {
            if (faceUp)
            {
                view.SetFaceUp(true);
                views[view.Card] = view;
            }
            view.Rect.anchoredPosition = LocalPosition(deck);
            view.Rect.localScale = Vector3.one * (seat == HumanSeat ? HandScale : OpponentScale);
            hands[seat].Add(view);
        }

        /// <summary>A face-down card of unknown identity. It is never entered into <c>views</c>.</summary>
        private CardView CreateHiddenCard()
        {
            CardView view = CreateCard(new Card(Suit.Oros, 1));
            view.name = "Hidden Card";
            return view;
        }

        /// <summary>The online deal: this player's cards face up, the opponent's as backs.</summary>
        public IEnumerator PlayOnlineDeal(IReadOnlyList<Card> myHand, int opponentCount, int stockRemaining)
        {
            ClearHand(HumanSeat);
            ClearHand(OpponentSeat);
            int remaining = stockRemaining + myHand.Count + opponentCount;
            int cardsEach = Mathf.Max(myHand.Count, opponentCount);
            for (int i = 0; i < cardsEach; i++)
            {
                for (int seat = 0; seat < 2; seat++)
                {
                    int count = seat == HumanSeat ? myHand.Count : opponentCount;
                    if (i >= count) continue;
                    CardView view = seat == HumanSeat ? CreateCard(myHand[i]) : CreateHiddenCard();
                    view.Rect.anchoredPosition = LocalPosition(deck);
                    view.Rect.localScale = Vector3.one * DeckScale;
                    if (seat == HumanSeat)
                    {
                        views[view.Card] = view;
                        view.SetFaceUp(true);
                    }
                    hands[seat].Add(view);
                    SetDeckCount(--remaining);
                    sound.PlayDeal();
                    GetHandSlot(seat, i, count, out Vector2 position, out float angle);
                    StartCoroutine(Move(view.Rect, position, seat == HumanSeat ? HandScale : OpponentScale, angle, MoveTime));
                    yield return new WaitForSeconds(0.09f);
                }
            }
            yield return new WaitForSeconds(MoveTime);
        }

        private void ClearHand(int seat)
        {
            foreach (CardView view in hands[seat])
            {
                if (views.TryGetValue(view.Card, out CardView known) && known == view) views.Remove(view.Card);
                Destroy(view.gameObject);
            }
            hands[seat].Clear();
        }

        /// <summary>
        /// Prepares and returns the animation of one played card, or null if the screen does not hold
        /// the cards the server names (the caller then asks for a snapshot).
        /// </summary>
        public IEnumerator PlayOnlineCardPlayed(int viewSeat, Card card, List<Card> captured)
        {
            foreach (Card taken in captured)
            {
                CardView onTable = ViewOf(taken);
                if (onTable == null || !tableCards.Contains(onTable)) return null;
            }

            if (viewSeat == HumanSeat)
            {
                CardView mine = ViewOf(card);
                if (mine == null || !hands[HumanSeat].Contains(mine)) return null;
            }
            else
            {
                int last = hands[OpponentSeat].Count - 1;
                if (last < 0 || ViewOf(card) != null) return null;
                // Turn one face-down card into the card the server revealed, where it lies.
                CardView hidden = hands[OpponentSeat][last];
                CardView real = CreateCard(card);
                real.Rect.anchoredPosition = hidden.Rect.anchoredPosition;
                real.Rect.localScale = hidden.Rect.localScale;
                real.Rect.localEulerAngles = hidden.Rect.localEulerAngles;
                hands[OpponentSeat][last] = real;
                views[card] = real;
                Destroy(hidden.gameObject);
            }

            return PlayCardPlayed(new CardPlayedEvent { Seat = viewSeat, Card = card, Captured = captured });
        }

        /// <summary>The cards a tally sweeps must be on screen; false asks the caller to resync.</summary>
        public bool CanSweep(IReadOnlyList<Card> leftover)
        {
            foreach (Card card in leftover)
            {
                if (ViewOf(card) == null) return false;
            }
            return true;
        }

        /// <summary>The end of an online match. <paramref name="won"/> is null when there is no result.</summary>
        public void ShowOnlineResult(string title, string detail, bool? won)
        {
            SetActiveSeat(-1);
            SetAnnounceButton(null);
            hintLabel.text = "";
            callout.gameObject.SetActive(false);

            Sprite illustration = won == null ? null : won.Value ? victoryIllustration : defeatIllustration;
            if (won != null) sound.PlayResult(won.Value);
            resultIllustration.sprite = illustration;
            resultIllustration.enabled = illustration != null;
            if (illustration == null)
            {
                resultTitle.rectTransform.anchoredPosition = new Vector2(0f, 100f);
                resultScore.rectTransform.anchoredPosition = new Vector2(0f, 10f);
            }
            resultTitle.text = title;
            resultTitle.color = won == true ? Palette.Gold : Palette.Silver;
            resultTitle.enableAutoSizing = true;
            resultTitle.fontSizeMin = 40f;
            resultTitle.fontSizeMax = 88f;
            resultScore.richText = false;
            resultScore.text = detail;
            playAgainButton.gameObject.SetActive(false);
            cardLayer.gameObject.SetActive(false);
            resultOverlay.transform.SetAsLastSibling();
            resultOverlay.SetActive(true);
        }
    }
}
