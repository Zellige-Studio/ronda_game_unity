using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Zellige.Spike.Decode;
using Zellige.Spike.Dto;

namespace Zellige.Spike.Tests
{
    /// <summary>
    /// U-2 spike, S4: real server frames (Assets/ZelligeSpike/Fixtures/*.bytes, recorded from the live
    /// M2.4 server) decoded through the same code the live client uses. The digests these tests log are
    /// compared with the ones the ARM64 IL2CPP device logs for the same files.
    /// </summary>
    public sealed class FixtureDecodeTests
    {
        private const string Folder = "Assets/ZelligeSpike/Fixtures";

        private static IEnumerable<(string name, byte[] bytes)> Fixtures() =>
            Directory.Exists(Folder)
                ? Directory.GetFiles(Folder, "*.bytes").OrderBy(p => p, StringComparer.Ordinal)
                    .Select(p => (Path.GetFileNameWithoutExtension(p), File.ReadAllBytes(p)))
                : Enumerable.Empty<(string, byte[])>();

        private static IEnumerable<(string name, RawFrame raw, object generic)> Decoded()
        {
            foreach (var (name, bytes) in Fixtures())
            {
                Assert.IsTrue(PayloadDecoder.TryReadFrame(bytes, out RawFrame raw), name + " is a ROOM_DATA frame");
                yield return (name, raw, PayloadDecoder.DecodeGeneric(raw));
            }
        }

        [Test]
        public void Fixtures_Exist_ForEveryLiveMessageType()
        {
            var types = Decoded().Select(d => d.raw.type).Distinct().ToList();
            foreach (string t in new[] { "welcome", "presence", "command_result", "match_snapshot", "match_events", "turn_options", "match_finished" })
            {
                CollectionAssert.Contains(types, t, "a fixture of " + t);
            }
        }

        [Test]
        public void EveryFixture_DecodesIntoItsDto_WithoutException()
        {
            foreach (var (name, raw, generic) in Decoded())
            {
                Assert.DoesNotThrow(() => PayloadDecoder.ToDto(raw.type, generic), name);
                Assert.IsNotNull(PayloadDecoder.ToDto(raw.type, generic), name);
            }
        }

        [Test]
        public void AllEightProjectedEventTypes_AreCovered_AndTyped()
        {
            var seen = new HashSet<string>();
            foreach (var (_, raw, generic) in Decoded().Where(d => d.raw.type == "match_events"))
            {
                var m = (MatchEventsMsg)PayloadDecoder.ToDto(raw.type, generic);
                Assert.AreEqual(m.toSeq - m.fromSeq + 1, m.events.Count, "events count matches fromSeq..toSeq");
                foreach (var e in m.events)
                {
                    Assert.IsNotInstanceOf<UnknownEventDto>(e, "every live event type is known: " + e.type);
                    seen.Add(e.type);
                }
            }
            CollectionAssert.AreEquivalent(new[] { "deckStarted", "dealStarted", "turnStarted", "cardPlayed", "announcementsResolved", "scoreAwarded", "deckTallied", "matchEnded" }, seen);
        }

        [Test]
        public void OptionalKeys_AbsentAndPresent()
        {
            var results = Decoded().Where(d => d.raw.type == "command_result").Select(d => (CommandResultMsg)PayloadDecoder.ToDto(d.raw.type, d.generic)).ToList();
            Assert.IsTrue(results.Any(r => r.ok && r.code == null && r.@sealed == null && r.roster == null && r.expectedSeq == null), "an ok result with every optional key absent");
            Assert.IsTrue(results.Any(r => r.ok && r.@sealed != null && (r.@sealed.kind == "ronda" || r.@sealed.kind == "tringla")), "a successful announce carries 'sealed'");
            Assert.IsTrue(results.Any(r => r.code == "ROSTER_CHANGED" && r.roster != null && r.roster.seats.Length > 0), "ROSTER_CHANGED carries 'roster'");

            var snapshots = Decoded().Where(d => d.raw.type == "match_snapshot").Select(d => (MatchSnapshotMsg)PayloadDecoder.ToDto(d.raw.type, d.generic)).ToList();
            Assert.IsTrue(snapshots.Any(s => s.result == null), "a start snapshot without 'result'");
            Assert.IsTrue(snapshots.Any(s => s.result != null && s.result.reason == "normal"), "a resync snapshot with 'result'");
        }

        [Test]
        public void SignedValues_MinusOne_AreKept()
        {
            var events = Decoded().Where(d => d.raw.type == "match_events")
                .SelectMany(d => ((MatchEventsMsg)PayloadDecoder.ToDto(d.raw.type, d.generic)).events).ToList();
            var minusOne = events.OfType<DeckTalliedDto>().Any(t => t.leftoverTo == -1 || t.lastCapturer == -1)
                || events.OfType<AnnouncementsResolvedDto>().Any(a => a.winner == -1)
                || Decoded().Where(d => d.raw.type == "match_finished").Any(d => ((MatchFinishedMsg)PayloadDecoder.ToDto(d.raw.type, d.generic)).winnerSeat == -1);
            Assert.IsTrue(minusOne, "at least one fixture carries a -1 seat value, decoded as -1");
        }

        [Test]
        public void CapturePreviews_StringKeys_BecomeLegalCardIds()
        {
            foreach (var (name, raw, generic) in Decoded().Where(d => d.raw.type == "turn_options" || d.raw.type == "match_snapshot"))
            {
                int[] legal; Dictionary<int, int[]> previews;
                if (raw.type == "turn_options") { var t = (TurnOptionsMsg)PayloadDecoder.ToDto(raw.type, generic); legal = t.legalCardIds; previews = t.capturePreviews; }
                else { var s = (MatchSnapshotMsg)PayloadDecoder.ToDto(raw.type, generic); legal = s.legalCardIds; previews = s.capturePreviews; }
                CollectionAssert.AreEquivalent(legal, previews.Keys, name + ": preview keys are the legal cards");
                foreach (var v in previews.Values) Assert.IsTrue(v.All(c => c >= 0 && c <= 39), name);
            }
        }

        [Test]
        public void IntegerConversion_AcceptsEveryMsgpackWidth()
        {
            foreach (object v in new object[] { (byte)7, (sbyte)-1, (short)300, (ushort)300, 70000, 70000u, 70000L, 70000UL, 3f, 3d, 3m })
            {
                Assert.DoesNotThrow(() => PayloadDecoder.ToInt(v), v.GetType().Name);
            }
            Assert.AreEqual(-1, PayloadDecoder.ToInt((sbyte)-1));
            Assert.Throws<FormatException>(() => PayloadDecoder.ToInt(2.5d));
            Assert.Throws<FormatException>(() => PayloadDecoder.ToInt("3"));
        }

        [Test]
        public void UnknownEventType_IsSkippedNotThrown()
        {
            var e = PayloadDecoder.Event(new Dictionary<string, object> { { "type", "futureThing" }, { "x", 1 } });
            Assert.IsInstanceOf<UnknownEventDto>(e);
            Assert.AreEqual("futureThing", e.type);
        }

        [Test]
        public void Digests_AreLoggedForTheDeviceComparison()
        {
            SpikeLog.Begin();
            string total = SpikeScenarios.FixtureDigests(Fixtures());
            UnityEngine.Debug.Log("[U2] EditMode fixture_total " + total);
            Assert.IsNotEmpty(total);
        }
    }
}
