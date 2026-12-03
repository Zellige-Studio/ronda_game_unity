using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Colyseus;
using Colyseus.Schema;
using Colyseus.Schema.Utils;
using GameDevWare.Serialization;
using Zellige.Spike.Dto;

namespace Zellige.Spike.Decode
{
    /// <summary>A server room message as it arrived on the socket: the whole frame and its type.</summary>
    [Serializable]
    public sealed class RawFrame
    {
        public string type;      // message type ("welcome", "match_events", …)
        public byte[] bytes;     // the complete frame: [ROOM_DATA code][type][msgpack payload]
        public int payloadOffset;
    }

    /// <summary>
    /// U-2 spike decoder for contract 1.1.0 payloads. It decodes exactly like the SDK does for a
    /// ROOM_DATA frame (<c>Decode.DecodeString</c> for the type, then <c>MsgPack.Deserialize</c> on
    /// the rest), into a generic dictionary, then maps that dictionary into the typed DTOs. The
    /// mapping handles every msgpack integer width, absent optional keys, -1 seats,
    /// <c>capturePreviews</c> (string keys) and the mixed <c>events</c> array.
    /// </summary>
    public static class PayloadDecoder
    {
        // ---------- Frames ----------

        /// <summary>Splits a ROOM_DATA frame into its type and payload offset (same steps as the SDK's Room.ParseMessage).</summary>
        public static bool TryReadFrame(byte[] frame, out RawFrame raw)
        {
            raw = null;
            if (frame == null || frame.Length < 2 || frame[0] != Protocol.ROOM_DATA) return false;
            var it = new Iterator { Offset = 1 };
            if (Colyseus.Schema.Utils.Decode.NumberCheck(frame, it)) return false;   // numeric message types are not used by Zellige
            string type = Colyseus.Schema.Utils.Decode.DecodeString(frame, it);
            raw = new RawFrame { type = type, bytes = frame, payloadOffset = it.Offset };
            return true;
        }

        /// <summary>The payload as a generic msgpack object graph (dictionaries, lists, numbers, strings, bools, null).</summary>
        public static object DecodeGeneric(RawFrame raw)
        {
            if (raw.bytes.Length <= raw.payloadOffset) return null;
            return MsgPack.Deserialize(typeof(Dictionary<string, object>),
                new MemoryStream(raw.bytes, raw.payloadOffset, raw.bytes.Length - raw.payloadOffset, false));
        }

        /// <summary>The payload decoded by the SDK's serializer straight into a class (the "typed" OnMessage&lt;T&gt; path).</summary>
        public static object DecodeTyped(RawFrame raw, System.Type type)
        {
            return MsgPack.Deserialize(type, new MemoryStream(raw.bytes, raw.payloadOffset, raw.bytes.Length - raw.payloadOffset, false));
        }

        // ---------- Dictionary → DTO ----------

        public static object ToDto(string messageType, object payload)
        {
            var d = payload as IDictionary;
            switch (messageType)
            {
                case "welcome": return new WelcomeMsg
                {
                    protocolVersion = Int(d, "protocolVersion"), rulesetVersion = Int(d, "rulesetVersion"), roomId = Str(d, "roomId"),
                    yourSeat = Int(d, "yourSeat"), seatCount = Int(d, "seatCount"), visibility = Str(d, "visibility"),
                    phase = Str(d, "phase"), yourLastSeq = Int(d, "yourLastSeq"),
                };
                case "presence": return new PresenceMsg { seat = Int(d, "seat"), status = Str(d, "status") };
                case "command_result": return CommandResult(d);
                case "turn_options": return new TurnOptionsMsg
                {
                    eventSeq = Int(d, "eventSeq"), legalCardIds = Ints(d, "legalCardIds"),
                    announceableRanks = Ints(d, "announceableRanks"), capturePreviews = Previews(d, "capturePreviews"),
                };
                case "match_finished": return Finished(d);
                case "match_snapshot": return Snapshot(d);
                case "match_events": return new MatchEventsMsg
                {
                    fromSeq = Int(d, "fromSeq"), toSeq = Int(d, "toSeq"),
                    events = List(d, "events").Select(e => Event(e as IDictionary)).ToList(),
                };
                case "matchmaking_timeout":
                case "ready_timeout":
                    return new SortedDictionary<string, object>();   // empty payloads
                default:
                    return null;   // unknown message type: the caller logs and ignores it
            }
        }

        public static CommandResultMsg CommandResult(IDictionary d)
        {
            var r = new CommandResultMsg { seq = Int(d, "seq"), ok = Bool(d, "ok"), code = Has(d, "code") ? Str(d, "code") : null };
            if (Has(d, "expectedSeq")) r.expectedSeq = Int(d, "expectedSeq");
            if (Has(d, "sealed")) { var s = (IDictionary)d["sealed"]; r.@sealed = new SealedDto { rank = Int(s, "rank"), kind = Str(s, "kind") }; }
            if (Has(d, "roster"))
            {
                var ro = (IDictionary)d["roster"];
                r.roster = new RosterDto
                {
                    rosterVersion = Int(ro, "rosterVersion"),
                    seats = List(ro, "seats").Select(x => (IDictionary)x).Select(x => new RosterSeatDto
                    { seat = Int(x, "seat"), displayName = Str(x, "displayName"), connected = Bool(x, "connected"), ready = Bool(x, "ready") }).ToArray(),
                };
            }
            return r;
        }

        public static MatchFinishedMsg Finished(IDictionary d) => new MatchFinishedMsg
        { reason = Str(d, "reason"), winnerSeat = Int(d, "winnerSeat"), scores = Ints(d, "scores"), finalEventSeq = Int(d, "finalEventSeq") };

        public static MatchSnapshotMsg Snapshot(IDictionary d)
        {
            var s = new MatchSnapshotMsg
            {
                eventSeq = Int(d, "eventSeq"), yourLastSeq = Int(d, "yourLastSeq"), phase = Str(d, "phase"), yourSeat = Int(d, "yourSeat"),
                dealer = Int(d, "dealer"), currentPlayer = Int(d, "currentPlayer"), deckRound = Int(d, "deckRound"), dealNumber = Int(d, "dealNumber"),
                scores = Ints(d, "scores"), pileCounts = Ints(d, "pileCounts"), stockCount = Int(d, "stockCount"), table = Ints(d, "table"),
                yourHand = Ints(d, "yourHand"), handCounts = Ints(d, "handCounts"), announceWindowOpen = Bool(d, "announceWindowOpen"),
                yourSealedAnnouncements = List(d, "yourSealedAnnouncements").Select(x => (IDictionary)x)
                    .Select(x => new SealedDto { rank = Int(x, "rank"), kind = Str(x, "kind") }).ToArray(),
                seats = List(d, "seats").Select(x => (IDictionary)x).Select(x => new SnapshotSeatDto
                {
                    displayName = Str(x, "displayName"), connected = Bool(x, "connected"),
                    graceRemainingMs = Has(x, "graceRemainingMs") ? Int(x, "graceRemainingMs") : (int?)null,
                }).ToArray(),
                legalCardIds = Ints(d, "legalCardIds"), announceableRanks = Ints(d, "announceableRanks"),
                capturePreviews = Previews(d, "capturePreviews"),
            };
            if (Has(d, "result")) s.result = Finished((IDictionary)d["result"]);
            return s;
        }

        public static GameEventDto Event(IDictionary e)
        {
            string type = Str(e, "type");
            switch (type)
            {
                case "deckStarted": return new DeckStartedDto { type = type, deckRound = Int(e, "deckRound"), dealer = Int(e, "dealer") };
                case "dealStarted": return new DealStartedDto { type = type, dealNumber = Int(e, "dealNumber"), yourHand = Ints(e, "yourHand"), handCounts = Ints(e, "handCounts"), stockRemaining = Int(e, "stockRemaining") };
                case "turnStarted": return new TurnStartedDto { type = type, seat = Int(e, "seat") };
                case "cardPlayed": return new CardPlayedDto { type = type, seat = Int(e, "seat"), card = Int(e, "card"), captured = Ints(e, "captured"), isCapture = Bool(e, "isCapture") };
                case "announcementsResolved": return new AnnouncementsResolvedDto
                {
                    type = type, winner = Int(e, "winner"),
                    announcements = List(e, "announcements").Select(x => (IDictionary)x).Select(x => new AnnouncementDto
                    { seat = Int(x, "seat"), rank = Int(x, "rank"), isTringla = Bool(x, "isTringla"), value = Int(x, "value"), count = Int(x, "count") }).ToArray(),
                };
                case "scoreAwarded": return new ScoreAwardedDto { type = type, seat = Int(e, "seat"), points = Int(e, "points"), requested = Int(e, "requested"), reason = Str(e, "reason"), newScore = Int(e, "newScore") };
                case "deckTallied": return new DeckTalliedDto { type = type, leftover = Ints(e, "leftover"), leftoverTo = Int(e, "leftoverTo"), lastCapturer = Int(e, "lastCapturer"), pileCounts = Ints(e, "pileCounts"), dealer = Int(e, "dealer") };
                case "matchEnded": return new MatchEndedDto { type = type, winner = Int(e, "winner"), scores = Ints(e, "scores") };
                default:
                    var raw = new SortedDictionary<string, object>(StringComparer.Ordinal);
                    foreach (DictionaryEntry kv in e) raw[kv.Key.ToString()] = kv.Value;
                    return new UnknownEventDto { type = type ?? "(missing)", raw = raw };
            }
        }

        // ---------- Field readers (strict: a missing required field throws, so the spike sees it) ----------

        public static bool Has(IDictionary d, string key) => d != null && d.Contains(key);

        private static object Req(IDictionary d, string key)
        {
            if (!Has(d, key)) throw new FormatException("missing field '" + key + "'");
            return d[key];
        }

        /// <summary>Any msgpack number (byte, sbyte, short, ushort, int, uint, long, ulong, float, double) → int, if integral.</summary>
        public static int ToInt(object v)
        {
            switch (v)
            {
                case byte b: return b;
                case sbyte sb: return sb;
                case short s: return s;
                case ushort us: return us;
                case int i: return i;
                case uint ui: return checked((int)ui);
                case long l: return checked((int)l);
                case ulong ul: return checked((int)ul);
                case float f when f == Math.Floor(f): return checked((int)f);
                case double d when d == Math.Floor(d): return checked((int)d);
                case decimal m when m == Math.Floor(m): return checked((int)m);
                default: throw new FormatException("not an integer: " + (v == null ? "null" : v.GetType().Name + " " + v));
            }
        }

        public static int Int(IDictionary d, string key) => ToInt(Req(d, key));
        public static bool Bool(IDictionary d, string key) => Req(d, key) is bool b ? b : throw new FormatException("not a bool: " + key);
        public static string Str(IDictionary d, string key) { var v = Req(d, key); return v == null ? null : v as string ?? throw new FormatException("not a string: " + key); }

        public static IEnumerable<object> List(IDictionary d, string key)
        {
            var v = Req(d, key);
            if (v is string || !(v is IEnumerable e)) throw new FormatException("not a list: " + key);
            return e.Cast<object>();
        }

        public static int[] Ints(IDictionary d, string key) => List(d, key).Select(ToInt).ToArray();

        /// <summary>capturePreviews: string card-id keys → int; each value a list of card ids ([] = a drop).</summary>
        public static Dictionary<int, int[]> Previews(IDictionary d, string key)
        {
            var src = Req(d, key) as IDictionary ?? throw new FormatException("not a map: " + key);
            var map = new Dictionary<int, int[]>();
            foreach (DictionaryEntry kv in src)
            {
                int card = int.Parse(kv.Key.ToString(), NumberStyles.None, CultureInfo.InvariantCulture);
                map[card] = ((IEnumerable)kv.Value).Cast<object>().Select(ToInt).ToArray();
            }
            return map;
        }

        // ---------- Canonical dump (for the Editor vs device comparison, S4) ----------

        /// <summary>
        /// A fixed-format text form of any decoded value: invariant culture, dictionary keys sorted
        /// ordinally, class fields sorted by name, numbers normalised to integers where integral,
        /// null written as "null". Equal dumps ⇔ equal decoded values.
        /// </summary>
        public static string Canonical(object value)
        {
            var sb = new StringBuilder();
            Write(sb, value);
            return sb.ToString();
        }

        public static string Sha256(string text)
        {
            using (var sha = SHA256.Create())
            {
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
            }
        }

        private static void Write(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); return;
                case string s: sb.Append('"').Append(s.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"'); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case byte _: case sbyte _: case short _: case ushort _: case int _: case uint _: case long _: case ulong _:
                    sb.Append(Convert.ToInt64(v, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)); return;
                case float _: case double _: case decimal _:
                    double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                    sb.Append(d == Math.Floor(d) && Math.Abs(d) < 9e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case IDictionary map:
                    sb.Append('{');
                    bool first = true;
                    foreach (var key in map.Keys.Cast<object>().Select(k => k.ToString()).OrderBy(k => k, StringComparer.Ordinal))
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        sb.Append('"').Append(key).Append("\":");
                        object entry = null;
                        foreach (DictionaryEntry kv in map) if (kv.Key.ToString() == key) { entry = kv.Value; break; }
                        Write(sb, entry);
                    }
                    sb.Append('}');
                    return;
                case IEnumerable list:
                    sb.Append('[');
                    bool firstItem = true;
                    foreach (var item in list) { if (!firstItem) sb.Append(','); firstItem = false; Write(sb, item); }
                    sb.Append(']');
                    return;
                default:
                    sb.Append('<').Append(v.GetType().Name).Append('>').Append('{');
                    bool firstField = true;
                    foreach (var f in v.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance).OrderBy(f => f.Name, StringComparer.Ordinal))
                    {
                        if (!firstField) sb.Append(',');
                        firstField = false;
                        sb.Append(f.Name).Append(':');
                        Write(sb, f.GetValue(v));
                    }
                    sb.Append('}');
                    return;
            }
        }
    }
}
