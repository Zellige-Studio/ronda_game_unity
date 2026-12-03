using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Colyseus.Schema;
using GameDevWare.Serialization;
using NUnit.Framework;
using Zellige.Game;
using Zellige.Online.Protocol;

namespace Zellige.Tests.Online
{
    /// <summary>The client protocol layer, decoded from frames recorded from the live M2.4 server.</summary>
    public sealed class OnlineProtocolTests
    {
        private const string Folder = "Assets/Zellige/Tests/EditMode/Online/Fixtures";

        private static List<(string name, string type, object dto)> Fixtures()
        {
            var list = new List<(string, string, object)>();
            foreach (string path in Directory.GetFiles(Folder, "*.bytes").OrderBy(p => p))
            {
                byte[] frame = File.ReadAllBytes(path);
                var it = new Iterator { Offset = 1 };
                string type = Colyseus.Schema.Utils.Decode.DecodeString(frame, it);
                object payload = MsgPack.Deserialize(typeof(Dictionary<string, object>),
                    new MemoryStream(frame, it.Offset, frame.Length - it.Offset, false));
                list.Add((Path.GetFileName(path), type, MessageDecoder.Decode(type, (IDictionary)payload)));
            }
            return list;
        }

        [Test]
        public void EveryRecordedServerFrame_Decodes()
        {
            var all = Fixtures();
            Assert.GreaterOrEqual(all.Count, 20);
            // The two timeouts have no payload: the session handles them by type, so there is no DTO.
            foreach (var f in all) Assert.AreEqual(f.type == "matchmaking_timeout" || f.type == "ready_timeout", f.dto == null, f.name);
            foreach (string type in new[] { "welcome", "presence", "command_result", "match_snapshot", "match_events", "turn_options", "match_finished" })
            {
                Assert.IsTrue(all.Any(f => f.type == type), "a frame of " + type);
            }
            var events = all.Select(f => f.dto).OfType<MatchEventsMsg>().SelectMany(m => m.events).ToList();
            Assert.IsFalse(events.Any(e => e is UnknownEventDto));
            Assert.AreEqual(8, events.Select(e => e.type).Distinct().Count(), "all eight event types");
            Assert.IsTrue(all.Select(f => f.dto).OfType<CommandResultMsg>().Any(r => r.@sealed != null));
            Assert.IsTrue(all.Select(f => f.dto).OfType<CommandResultMsg>().Any(r => r.roster != null && r.code == "ROSTER_CHANGED"));
            Assert.IsTrue(all.Select(f => f.dto).OfType<MatchSnapshotMsg>().Any(s => s.result != null));
            foreach (var t in all.Select(f => f.dto).OfType<TurnOptionsMsg>())
            {
                CollectionAssert.AreEquivalent(t.legalCardIds, t.capturePreviews.Keys);
            }
        }

        [Test]
        public void CardIds_MatchTheDisplayCardIds()
        {
            for (int id = 0; id < 40; id++) Assert.AreEqual(id, OnlineGameController.CardOf(id).Id);
        }

        // ---------- Command numbering ----------

        private static Dictionary<string, object> Payload() => new Dictionary<string, object> { { "cardId", 3 } };
        private static CommandResultMsg Result(int seq, string code = null, int? expected = null) =>
            new CommandResultMsg { seq = seq, ok = code == null, code = code, expectedSeq = expected };

        [Test]
        public void Sequencer_SharesOneCounter_WithOneCommandInFlight()
        {
            var s = new CommandSequencer();
            s.Reset(0);
            PendingCommand first = s.TryBegin("set_ready", Payload());
            Assert.AreEqual(1, first.Seq);
            Assert.AreEqual(1, first.Payload["seq"]);
            Assert.IsNull(s.TryBegin("play_card", Payload()), "one unacknowledged command");
            Assert.AreEqual(ResultAction.Ignore, s.OnResult(Result(7)));
            Assert.AreEqual(ResultAction.Completed, s.OnResult(Result(1, "ROSTER_CHANGED")), "a cached rejection consumes the seq");
            Assert.AreEqual(2, s.TryBegin("play_card", Payload()).Seq);
        }

        [Test]
        public void Sequencer_RateLimit_KeepsTheSameSeq_AndSequenceErrorsAskForResync()
        {
            var s = new CommandSequencer();
            s.Reset(4);
            PendingCommand command = s.TryBegin("play_card", Payload());
            Assert.AreEqual(ResultAction.RetrySame, s.OnResult(Result(5, "RATE_LIMITED")));
            Assert.AreSame(command, s.Pending);
            Assert.AreEqual(ResultAction.Resync, s.OnResult(Result(5, "SEQ_GAP", 3)));
            Assert.AreEqual(3, s.TryBegin("play_card", Payload()).Seq);
            s.Reset(9);
            Assert.IsNull(s.Pending, "a snapshot drops the pending command");
            Assert.AreEqual(10, s.TryBegin("announce", Payload()).Seq);
        }

        // ---------- Match model ----------

        private static MatchSnapshotMsg Snapshot(int eventSeq) => new MatchSnapshotMsg
        {
            eventSeq = eventSeq, yourSeat = 1, currentPlayer = 1, dealer = 0, stockCount = 32,
            scores = new[] { 0, 0 }, pileCounts = new[] { 0, 0 }, handCounts = new[] { 4, 4 }, table = new int[0],
            yourHand = new[] { 1, 2, 3, 4 }, seatNames = new[] { "A", "B" }, legalCardIds = new[] { 1, 2, 3, 4 },
            announceableRanks = new int[0], capturePreviews = new Dictionary<int, int[]>()
        };

        [Test]
        public void Model_SuppressesDuplicates_AndDetectsGaps()
        {
            var model = new OnlineMatchModel();
            model.Load(Snapshot(5));

            Assert.AreEqual(BatchCheck.Duplicate, model.Check(new MatchEventsMsg { fromSeq = 1, toSeq = 5 }, out _), "the start batch");
            Assert.AreEqual(BatchCheck.Gap, model.Check(new MatchEventsMsg { fromSeq = 7, toSeq = 8 }, out _));
            Assert.AreEqual(BatchCheck.Apply, model.Check(new MatchEventsMsg { fromSeq = 4, toSeq = 7 }, out int first));
            Assert.AreEqual(2, first, "events 4 and 5 are already applied");
        }

        [Test]
        public void Model_FollowsPlays_AndDropsSpentAndStaleOptions()
        {
            var model = new OnlineMatchModel();
            model.Load(Snapshot(5));

            model.Apply(new CardPlayedDto { seat = 1, card = 2, captured = new int[0] });
            Assert.AreEqual(0, model.LegalCards.Count, "options are spent by a play");
            CollectionAssert.AreEqual(new[] { 2 }, model.Table);
            CollectionAssert.AreEqual(new[] { 1, 3, 4 }, model.Hand);
            model.Apply(new CardPlayedDto { seat = 0, card = 12, captured = new[] { 2 }, isCapture = true });
            Assert.AreEqual(0, model.Table.Count);
            CollectionAssert.AreEqual(new[] { 2, 0 }, model.PileCounts);
            Assert.AreEqual(7, model.EventSeq);

            var options = new TurnOptionsMsg { eventSeq = 6, legalCardIds = new[] { 1 }, announceableRanks = new int[0] };
            Assert.IsFalse(model.Apply(options), "older than the applied events");
            options.eventSeq = 7;
            Assert.IsTrue(model.Apply(options));
            CollectionAssert.AreEqual(new[] { 1 }, model.LegalCards);
        }

        [Test]
        public void ErrorCodes_MapToRetryOrMessage()
        {
            foreach (int code in new[] { 7101, 7102, 7103, 7104, 525, 7111, 7112, 526 })
            {
                Assert.IsTrue(ErrorMap.ForMatchmaking(code).Retry, code.ToString());
            }
            Assert.AreEqual(ErrorMap.Update, ErrorMap.ForMatchmaking(7105).TextKey);
            Assert.AreEqual(ErrorMap.AlreadyInMatch, ErrorMap.ForMatchmaking(7106).TextKey);
            Assert.IsFalse(ErrorMap.ForMatchmaking(7106).Retry);
            Assert.IsFalse(ErrorMap.ForMatchmaking(7109).Retry);
            Assert.AreEqual(ErrorMap.Network, ErrorMap.ForMatchmaking(0).TextKey);
            foreach (string key in new[] { ErrorMap.Auth, ErrorMap.Update, ErrorMap.AlreadyInMatch, ErrorMap.Draining,
                         ErrorMap.RateLimited, ErrorMap.RoomGone, ErrorMap.Busy, ErrorMap.Network, ErrorMap.Generic })
            {
                Assert.IsTrue(Zellige.App.TextCatalog.Has(key), key);
            }
        }
    }
}
