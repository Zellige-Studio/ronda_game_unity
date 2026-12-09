using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Zellige.App;
using Zellige.Game;
using Zellige.Online;
using Zellige.UI;

namespace Zellige.Tests.PlayMode
{
    /// <summary>
    /// The online match screen on the real Game.unity, driven by server messages handed straight to
    /// the session. There is no network and no server; saved data goes to a temporary folder.
    /// </summary>
    public sealed class OnlineMatchPlayModeTests
    {
        private const float TimeoutSeconds = 20f;
        private const string OnlineTarget = "FIRST TO 41 POINTS";

        private string folder;
        private LocalDataStore store;
        private FakeRoom room;
        private OnlineSession session;
        private OnlineGameController controller;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "zellige-online-tests", Guid.NewGuid().ToString("N"));
            store = new LocalDataStore(folder);
            store.LoadAll(DateTime.UtcNow);
            AppData.UseStore(store);
            MatchHandoff.Clear();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            OnlineService.EndSession();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        // ---------- Leaving ----------

        [UnityTest]
        public IEnumerator LeaveDialog_DoesNotPauseTheOnlineMatch()
        {
            yield return StartOnlineMatch();

            Assert.IsTrue(BackButtonRouter.Current.Press());
            Assert.IsTrue(controller.Screen.LeaveDialog.IsOpen);
            Assert.AreEqual(1f, Time.timeScale, "the server does not wait for the question");

            // The opponent plays while the question is open; the animation must run to its end.
            Events(1, CardPlayed(1, 15), TurnStarted(0));
            yield return Idle();

            Assert.AreEqual(1, controller.Screen.TableCount);
            Assert.IsTrue(controller.Screen.LeaveDialog.IsOpen, "playing a card does not answer the question");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator CancellingTheLeaveDialog_KeepsTheOnlineMatchPlayable()
        {
            yield return StartOnlineMatch();

            BackButtonRouter.Current.Press();
            BackButtonRouter.Current.Press(); // Back again = cancel
            Assert.IsFalse(controller.Screen.LeaveDialog.IsOpen);
            Assert.AreEqual(1f, Time.timeScale);

            BackButtonRouter.Current.Press();
            controller.Screen.LeaveDialog.CancelButton.onClick.Invoke();
            Assert.IsFalse(controller.Screen.LeaveDialog.IsOpen);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.AreEqual(SessionPhase.InRoom, session.Phase);

            CardView card = controller.Screen.ViewOf(OnlineGameController.CardOf(1));
            card.GetComponentInChildren<Button>().onClick.Invoke(); // select
            card.GetComponentInChildren<Button>().onClick.Invoke(); // play
            CollectionAssert.AreEqual(new[] { "play_card" }, room.Sent);
        }

        [UnityTest]
        public IEnumerator MatchEndingWhileTheLeaveDialogIsOpen_ClosesIt_AndShowsTheResult()
        {
            yield return StartOnlineMatch(scores: new[] { 40, 3 });
            BackButtonRouter.Current.Press();

            Events(1, Map("type", "scoreAwarded", "seat", 0, "points", 1, "requested", 1, "reason", "Missa", "newScore", 41),
                Map("type", "matchEnded", "winner", 0, "scores", List(41, 3)));
            Finish(0, 41, 3, 2);
            yield return WaitFor(() => controller.IsResultShown);

            Assert.IsTrue(controller.Screen.IsResultShown);
            Assert.IsFalse(controller.Screen.LeaveDialog.IsOpen);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.AreEqual("VICTORY", ResultText("Title"));
            Assert.AreEqual("A 41   –   3 B", ResultText("Score"));
        }

        // ---------- Result ----------

        [UnityTest]
        public IEnumerator Result_IsShownFromThisPlayersSide_AndSurvivesTheRoomClosing()
        {
            yield return StartOnlineMatch(seat: 1);

            Finish(0, 41, 12, 0);
            yield return WaitFor(() => controller.IsResultShown);
            room.Listener.OnClosed(4000);
            yield return Idle();

            Assert.IsTrue(controller.Screen.IsResultShown);
            Assert.AreEqual("DEFEAT", ResultText("Title"));
            Assert.AreEqual("B 12   –   41 A", ResultText("Score"));
            Assert.AreEqual(0, store.History.Records.Count, "online matches are not recorded locally");
        }

        // ---------- Target ----------

        [UnityTest]
        public IEnumerator Target_StaysVisibleAcrossADeckTransitionAndAResync()
        {
            yield return StartOnlineMatch();
            TextMeshProUGUI target = Target(controller.Screen);
            AssertShowsTheTarget(target);

            Events(1,
                Map("type", "deckTallied", "leftover", List(), "leftoverTo", -1, "lastCapturer", -1, "pileCounts", List(20, 20), "dealer", 0),
                Map("type", "deckStarted", "deckRound", 2, "dealer", 1),
                Map("type", "dealStarted", "dealNumber", 1, "yourHand", List(11, 12, 13, 14), "handCounts", List(4, 4), "stockRemaining", 32),
                TurnStarted(0));
            float end = Time.realtimeSinceStartup + TimeoutSeconds;
            while (session.Inbox.Count > 0 || controller.IsBusy)
            {
                Assert.Less(Time.realtimeSinceStartup, end);
                AssertShowsTheTarget(target);
                yield return null;
            }
            Assert.AreEqual(2, controller.Model.DeckRound);
            Assert.IsFalse(controller.IsResultShown, "the end of a deck is not the end of the match");
            AssertShowsTheTarget(target);

            Snapshot(0, new[] { 12, 9 }); // a resync redraws the whole table
            yield return Idle();
            AssertShowsTheTarget(target);
        }

        // ---------- Offline is unchanged ----------

        [UnityTest]
        public IEnumerator OfflineMatchAfterAnOnlineOne_StillPauses_AndKeepsItsScoreboardText()
        {
            yield return StartOnlineMatch();
            BackButtonRouter.Current.Press(); // left open across the scene change
            OnlineService.EndSession();

            yield return Load(SceneNavigator.GameScene);
            var offline = UnityEngine.Object.FindObjectOfType<GameController>();
            yield return WaitFor(() => offline.Session != null);

            Assert.IsNull(UnityEngine.Object.FindObjectOfType<OnlineGameController>());
            Assert.AreEqual("First to 41", Target(offline.Screen).text);
            BackButtonRouter.Current.Press();
            Assert.IsTrue(offline.Screen.LeaveDialog.IsOpen);
            Assert.AreEqual(0f, Time.timeScale);
            BackButtonRouter.Current.Press();
            Assert.AreEqual(1f, Time.timeScale);
        }

        // ---------- Helpers ----------

        private IEnumerator StartOnlineMatch(int seat = 0, int[] scores = null)
        {
            room = new FakeRoom();
            session = new OnlineSession(new GuestIdentity(new FakeApi(), new NoStore()), room, "A");
            session.Connect().Wait(); // every fake completes at once
            // OnlineService only builds sessions that use the real network, so the test hands it this one.
            SetStatic("Current", session);
            SetStatic("Config", new OnlineConfig());
            Snapshot(seat, scores ?? new[] { 0, 0 });

            yield return Load(SceneNavigator.GameScene);
            controller = UnityEngine.Object.FindObjectOfType<OnlineGameController>();
            Assert.IsNotNull(controller);
            yield return Idle();
        }

        private static void SetStatic(string property, object value) =>
            typeof(OnlineService).GetProperty(property).GetSetMethod(true).Invoke(null, new[] { value });

        private static IEnumerator Load(string scene)
        {
            SceneManager.LoadScene(scene, LoadSceneMode.Single);
            yield return null;
            yield return null; // let Start run
        }

        private static IEnumerator WaitFor(Func<bool> condition)
        {
            float end = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out after " + TimeoutSeconds + " s");
                yield return null;
            }
        }

        /// <summary>Every message received so far has been shown.</summary>
        private IEnumerator Idle() => WaitFor(() => controller.Model.Loaded && session.Inbox.Count == 0 && !controller.IsBusy);

        private void Snapshot(int seat, int[] scores) => room.Listener.OnMessage("match_snapshot", Map(
            "eventSeq", 0, "yourLastSeq", 1, "phase", "InProgress", "yourSeat", seat, "dealer", 1, "currentPlayer", seat,
            "deckRound", 1, "dealNumber", 1, "scores", List(scores[0], scores[1]), "pileCounts", List(0, 0), "stockCount", 32,
            "table", List(), "yourHand", List(1, 2, 3, 4), "handCounts", List(4, 4), "announceWindowOpen", false,
            "yourSealedAnnouncements", List(), "seats", List(Map("displayName", "A"), Map("displayName", "B")),
            "legalCardIds", List(1, 2, 3, 4), "announceableRanks", List(), "capturePreviews", Map()));

        private void Events(int fromSeq, params object[] events) => room.Listener.OnMessage("match_events",
            Map("fromSeq", fromSeq, "toSeq", fromSeq + events.Length - 1, "events", List(events)));

        private void Finish(int winner, int score0, int score1, int finalEventSeq) => room.Listener.OnMessage("match_finished",
            Map("reason", "normal", "winnerSeat", winner, "scores", List(score0, score1), "finalEventSeq", finalEventSeq));

        private static Dictionary<string, object> CardPlayed(int seat, int card) =>
            Map("type", "cardPlayed", "seat", seat, "card", card, "captured", List(), "isCapture", false);

        private static Dictionary<string, object> TurnStarted(int seat) => Map("type", "turnStarted", "seat", seat);

        private static Dictionary<string, object> Map(params object[] pairs)
        {
            var map = new Dictionary<string, object>();
            for (int i = 0; i < pairs.Length; i += 2) map[(string)pairs[i]] = pairs[i + 1];
            return map;
        }

        private static List<object> List(params object[] values) => new List<object>(values);

        private static TextMeshProUGUI Target(GameScreen screen) =>
            screen.transform.Find("Scoreboard/Target").GetComponent<TextMeshProUGUI>();

        private static void AssertShowsTheTarget(TextMeshProUGUI target)
        {
            Assert.AreEqual(OnlineTarget, target.text);
            Assert.IsTrue(target.isActiveAndEnabled);
        }

        private string ResultText(string label) =>
            controller.Screen.LobbyButton.transform.parent.Find(label).GetComponent<TextMeshProUGUI>().text;

        private sealed class FakeApi : IServerApi
        {
            private static Task<GuestCredential> Guest() =>
                Task.FromResult(new GuestCredential { guestId = "g", token = "t", expiresAt = long.MaxValue / 2 });
            public Task<GuestCredential> CreateGuest() => Guest();
            public Task<GuestCredential> RefreshGuest(string guestToken) => Guest();
            public Task<string> NewJoinToken(string guestToken) => Task.FromResult("join");
        }

        private sealed class NoStore : ICredentialStore
        {
            public GuestCredential Load() => null;
            public void Save(GuestCredential credential) { }
            public void Clear() { }
        }

        private sealed class FakeRoom : IMatchmaker, IRoomLink
        {
            public readonly List<string> Sent = new List<string>();
            public IRoomListener Listener;

            public Task<IRoomLink> Join(string joinToken, string displayName, IRoomListener listener)
            {
                Listener = listener;
                return Task.FromResult<IRoomLink>(this);
            }

            public void Send(string type, Dictionary<string, object> payload) => Sent.Add(type);
            public void Leave() { }
        }
    }
}
