using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using Zellige.Online;
using Zellige.Online.Protocol;

namespace Zellige.Tests.Online
{
    /// <summary>
    /// Guest identity and session lifecycle against fakes (no network). Every fake completes at once,
    /// so the async methods run synchronously.
    /// </summary>
    public sealed class OnlineSessionTests
    {
        private const long Now = 1_000_000_000;

        private sealed class FakeApi : IServerApi
        {
            public readonly List<string> Calls = new List<string>();
            public Exception RefreshError, FirstSessionError;
            private int tokens;

            private GuestCredential Guest(string id) => new GuestCredential { guestId = id, token = "g" + (++tokens), expiresAt = Now + 30 * 86400 };
            public Task<GuestCredential> CreateGuest() { Calls.Add("create"); return Task.FromResult(Guest("new")); }

            public Task<GuestCredential> RefreshGuest(string guestToken)
            {
                Calls.Add("refresh");
                return RefreshError != null ? Task.FromException<GuestCredential>(RefreshError) : Task.FromResult(Guest("same"));
            }

            public Task<string> NewJoinToken(string guestToken)
            {
                Calls.Add("session");
                Exception error = FirstSessionError;
                FirstSessionError = null;
                return error != null ? Task.FromException<string>(error) : Task.FromResult("join" + (++tokens));
            }
        }

        private sealed class MemoryStore : ICredentialStore
        {
            public GuestCredential Value;
            public GuestCredential Load() => Value;
            public void Save(GuestCredential credential) => Value = credential;
            public void Clear() => Value = null;
        }

        private sealed class FakeRoom : IRoomLink
        {
            public readonly List<(string type, Dictionary<string, object> payload)> Sent = new List<(string, Dictionary<string, object>)>();
            public bool Left;
            public void Send(string type, Dictionary<string, object> payload) => Sent.Add((type, payload));
            public void Leave() => Left = true;
        }

        private sealed class FakeMatchmaker : IMatchmaker
        {
            public readonly FakeRoom Room = new FakeRoom();
            public readonly Queue<int> Failures = new Queue<int>();
            public readonly List<string> Tokens = new List<string>();
            public IRoomListener Listener;

            public Task<IRoomLink> Join(string joinToken, string displayName, IRoomListener listener)
            {
                Tokens.Add(joinToken);
                Listener = listener;
                return Failures.Count > 0
                    ? Task.FromException<IRoomLink>(new JoinException(Failures.Dequeue(), "failed"))
                    : Task.FromResult<IRoomLink>(Room);
            }
        }

        private static ApiException Api(string name) => new ApiException(name, 401, name);

        private FakeApi api;
        private MemoryStore store;
        private FakeMatchmaker matchmaker;
        private OnlineSession session;

        [SetUp]
        public void SetUp()
        {
            api = new FakeApi();
            store = new MemoryStore();
            matchmaker = new FakeMatchmaker();
            session = new OnlineSession(new GuestIdentity(api, store, () => Now), matchmaker, "Tester", _ => Task.CompletedTask);
        }

        private static Dictionary<string, object> Map(params object[] pairs)
        {
            var map = new Dictionary<string, object>();
            for (int i = 0; i < pairs.Length; i += 2) map[(string)pairs[i]] = pairs[i + 1];
            return map;
        }

        private static Roster Roster(int version, int seats)
        {
            var roster = new Roster { rosterVersion = version, seatCount = 2 };
            for (int i = 0; i < seats; i++) roster.seats.Add(new RosterSeat { seat = i, displayName = "p" + i, connected = true });
            return roster;
        }

        private void Join()
        {
            Assert.IsTrue(session.Connect().IsCompleted);
            matchmaker.Listener.OnMessage("welcome", Map("protocolVersion", 1, "rulesetVersion", 1, "roomId", "r", "yourSeat", 0,
                "seatCount", 2, "visibility", "public", "phase", "Waiting", "yourLastSeq", 0));
        }

        // ---------- Guest identity ----------

        [Test]
        public void Guest_IsCreatedOnce_ThenReused()
        {
            var identity = new GuestIdentity(api, store, () => Now);
            identity.NewJoinToken().Wait();
            identity.NewJoinToken().Wait();
            CollectionAssert.AreEqual(new[] { "create", "session", "session" }, api.Calls);
        }

        [Test]
        public void Guest_NearExpiry_IsRefreshed_AndReplacedOnlyWhenUnusable()
        {
            store.Value = new GuestCredential { guestId = "same", token = "old", expiresAt = Now + 86400 };
            var identity = new GuestIdentity(api, store, () => Now);
            identity.NewJoinToken().Wait();
            CollectionAssert.AreEqual(new[] { "refresh", "session" }, api.Calls);

            api.Calls.Clear();
            api.RefreshError = new ApiException(null, 0, "offline");
            store.Value.expiresAt = Now;
            Assert.Throws<AggregateException>(() => identity.NewJoinToken().Wait());
            Assert.IsNotNull(store.Value, "a network failure never discards the identity");

            api.Calls.Clear();
            api.RefreshError = Api("AUTH_EXPIRED");
            identity.NewJoinToken().Wait();
            CollectionAssert.AreEqual(new[] { "refresh", "create", "session" }, api.Calls);
        }

        [Test]
        public void Guest_RejectedBySession_IsRecreatedOnce()
        {
            store.Value = new GuestCredential { guestId = "x", token = "bad", expiresAt = Now + 30 * 86400 };
            api.FirstSessionError = Api("AUTH_INVALID");
            new GuestIdentity(api, store, () => Now).NewJoinToken().Wait();
            CollectionAssert.AreEqual(new[] { "session", "create", "session" }, api.Calls);
        }

        // ---------- Session ----------

        [Test]
        public void Matchmaking_RetriesTwice_WithAFreshTokenEachTime()
        {
            matchmaker.Failures.Enqueue(7104);
            matchmaker.Failures.Enqueue(7112);
            Join();
            Assert.AreEqual(SessionPhase.InRoom, session.Phase);
            Assert.AreEqual(3, matchmaker.Tokens.Count);
            CollectionAssert.AllItemsAreUnique(matchmaker.Tokens);
        }

        [Test]
        public void Matchmaking_FinalErrors_EndWithTheirMessage()
        {
            matchmaker.Failures.Enqueue(7106);
            session.Connect().Wait();
            Assert.AreEqual(EndReason.Failed, session.EndReason);
            Assert.AreEqual(ErrorMap.AlreadyInMatch, session.FailureKey);
            Assert.AreEqual(1, matchmaker.Tokens.Count);
        }

        [Test]
        public void Ready_NeedsARealRoster_UsesItsVersion_AndIsNeverRepeatedByItself()
        {
            Join();
            Assert.IsFalse(session.SetReady(true), "no state yet");

            matchmaker.Listener.OnRoster(Roster(3, 2));
            Assert.IsTrue(session.SetReady(true));
            Assert.AreEqual("set_ready", matchmaker.Room.Sent[0].type);
            Assert.AreEqual(3, matchmaker.Room.Sent[0].payload["rosterVersion"]);
            Assert.AreEqual(1, matchmaker.Room.Sent[0].payload["seq"]);

            matchmaker.Listener.OnRoster(Roster(4, 1));
            matchmaker.Listener.OnRoster(Roster(2, 2));
            Assert.AreEqual(4, session.Roster.rosterVersion, "an older roster is ignored");
            matchmaker.Listener.OnMessage("command_result", Map("seq", 1, "ok", false, "code", "ROSTER_CHANGED",
                "roster", Map("rosterVersion", 5, "seats", new List<object>
                    { Map("seat", 0, "displayName", "p0", "connected", true, "ready", false) })));
            session.Tick(100f);
            Assert.AreEqual(5, session.Roster.rosterVersion);
            Assert.AreEqual(1, matchmaker.Room.Sent.Count, "Ready waits for the player");
        }

        [Test]
        public void RateLimitedCommand_IsResentWithTheSameSeq()
        {
            Join();
            matchmaker.Listener.OnRoster(Roster(2, 2));
            session.Tick(10f);
            session.SetReady(true);
            matchmaker.Listener.OnMessage("command_result", Map("seq", 1, "ok", false, "code", "RATE_LIMITED"));
            session.Tick(10.2f);
            Assert.AreEqual(1, matchmaker.Room.Sent.Count);
            session.Tick(10.7f);
            Assert.AreEqual(2, matchmaker.Room.Sent.Count);
            Assert.AreEqual(1, matchmaker.Room.Sent[1].payload["seq"]);
        }

        [Test]
        public void TheSameCloseCode_MeansLeftOrRemoved_DependingOnWhoAsked()
        {
            Join();
            session.Leave();
            matchmaker.Listener.OnClosed(4000);
            Assert.IsTrue(matchmaker.Room.Left);
            Assert.AreEqual(EndReason.UserLeft, session.EndReason);

            SetUp();
            Join();
            matchmaker.Listener.OnClosed(4000);
            Assert.AreEqual(EndReason.ServerClosed, session.EndReason);
        }

        [TestCase("matchmaking_timeout", 4000, EndReason.MatchmakingTimeout)]
        [TestCase("ready_timeout", 4000, EndReason.ReadyTimeout)]
        [TestCase(null, 4001, EndReason.ServerShutdown)]
        [TestCase(null, 4002, EndReason.ProtocolError)]
        [TestCase(null, 1006, EndReason.ConnectionLost)]
        public void Closes_AreExplained(string message, int code, EndReason expected)
        {
            Join();
            if (message != null) matchmaker.Listener.OnMessage(message, Map());
            matchmaker.Listener.OnClosed(code);
            Assert.AreEqual(expected, session.EndReason);
        }

        [Test]
        public void CancellingBeforeTheJoinReturns_LeavesTheRoom()
        {
            var pending = new TaskCompletionSource<IRoomLink>();
            var slow = new SlowMatchmaker { Pending = pending };
            var cancelled = new OnlineSession(new GuestIdentity(api, store, () => Now), slow, "Tester", _ => Task.CompletedTask);
            Task connect = cancelled.Connect();
            cancelled.Leave();
            var room = new FakeRoom();
            pending.SetResult(room);
            connect.Wait(1000);
            Assert.IsTrue(room.Left);
            Assert.AreEqual(EndReason.UserLeft, cancelled.EndReason);
        }

        private sealed class SlowMatchmaker : IMatchmaker
        {
            public TaskCompletionSource<IRoomLink> Pending;
            public Task<IRoomLink> Join(string joinToken, string displayName, IRoomListener listener) => Pending.Task;
        }
    }
}
