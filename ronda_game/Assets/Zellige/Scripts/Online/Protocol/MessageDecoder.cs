using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Zellige.Online.Protocol
{
    /// <summary>
    /// Maps the generic msgpack object graph the SDK produces (dictionaries, lists, numbers of any
    /// width, strings, bools) into the DTOs. A missing required field throws <see cref="FormatException"/>.
    /// </summary>
    public static class MessageDecoder
    {
        /// <summary>The DTO of a server message, or null for a type this client does not handle.</summary>
        public static object Decode(string type, IDictionary d)
        {
            switch (type)
            {
                case "welcome": return new WelcomeMsg
                {
                    protocolVersion = Int(d, "protocolVersion"), rulesetVersion = Int(d, "rulesetVersion"), roomId = Str(d, "roomId"),
                    yourSeat = Int(d, "yourSeat"), seatCount = Int(d, "seatCount"), visibility = Str(d, "visibility"),
                    phase = Str(d, "phase"), yourLastSeq = Int(d, "yourLastSeq")
                };
                case "presence": return new PresenceMsg { seat = Int(d, "seat"), status = Str(d, "status") };
                case "command_result": return CommandResult(d);
                case "turn_options": return new TurnOptionsMsg
                {
                    eventSeq = Int(d, "eventSeq"), legalCardIds = Ints(d, "legalCardIds"),
                    announceableRanks = Ints(d, "announceableRanks"), capturePreviews = Previews(d, "capturePreviews")
                };
                case "match_finished": return Finished(d);
                case "match_snapshot": return Snapshot(d);
                case "match_events": return new MatchEventsMsg
                {
                    fromSeq = Int(d, "fromSeq"), toSeq = Int(d, "toSeq"),
                    events = Maps(d, "events").Select(Event).ToList()
                };
                default: return null;
            }
        }

        private static CommandResultMsg CommandResult(IDictionary d)
        {
            var r = new CommandResultMsg { seq = Int(d, "seq"), ok = Bool(d, "ok"), code = Has(d, "code") ? Str(d, "code") : null };
            if (Has(d, "expectedSeq")) r.expectedSeq = Int(d, "expectedSeq");
            if (Has(d, "sealed")) r.@sealed = Sealed(Map(d, "sealed"));
            if (Has(d, "roster"))
            {
                IDictionary ro = Map(d, "roster");
                List<RosterSeat> seats = Maps(ro, "seats").Select(x => new RosterSeat
                { seat = Int(x, "seat"), displayName = Str(x, "displayName"), connected = Bool(x, "connected"), ready = Bool(x, "ready") }).ToList();
                r.roster = new Roster { rosterVersion = Int(ro, "rosterVersion"), seats = seats };
            }
            return r;
        }

        private static SealedDto Sealed(IDictionary d) => new SealedDto { rank = Int(d, "rank"), kind = Str(d, "kind") };

        private static MatchFinishedMsg Finished(IDictionary d) => new MatchFinishedMsg
        { reason = Str(d, "reason"), winnerSeat = Int(d, "winnerSeat"), scores = Ints(d, "scores"), finalEventSeq = Int(d, "finalEventSeq") };

        private static MatchSnapshotMsg Snapshot(IDictionary d) => new MatchSnapshotMsg
        {
            eventSeq = Int(d, "eventSeq"), yourLastSeq = Int(d, "yourLastSeq"), phase = Str(d, "phase"), yourSeat = Int(d, "yourSeat"),
            dealer = Int(d, "dealer"), currentPlayer = Int(d, "currentPlayer"), deckRound = Int(d, "deckRound"), dealNumber = Int(d, "dealNumber"),
            scores = Ints(d, "scores"), pileCounts = Ints(d, "pileCounts"), stockCount = Int(d, "stockCount"), table = Ints(d, "table"),
            yourHand = Ints(d, "yourHand"), handCounts = Ints(d, "handCounts"), announceWindowOpen = Bool(d, "announceWindowOpen"),
            yourSealedAnnouncements = Maps(d, "yourSealedAnnouncements").Select(Sealed).ToArray(),
            seatNames = Maps(d, "seats").Select(x => Str(x, "displayName")).ToArray(),
            legalCardIds = Ints(d, "legalCardIds"), announceableRanks = Ints(d, "announceableRanks"),
            capturePreviews = Previews(d, "capturePreviews"),
            result = Has(d, "result") ? Finished(Map(d, "result")) : null
        };

        private static GameEventDto Event(IDictionary e)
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
                    announcements = Maps(e, "announcements").Select(x => new AnnouncementDto
                    { seat = Int(x, "seat"), rank = Int(x, "rank"), isTringla = Bool(x, "isTringla"), value = Int(x, "value"), count = Int(x, "count") }).ToArray()
                };
                case "scoreAwarded": return new ScoreAwardedDto { type = type, seat = Int(e, "seat"), points = Int(e, "points"), requested = Int(e, "requested"), reason = Str(e, "reason"), newScore = Int(e, "newScore") };
                case "deckTallied": return new DeckTalliedDto { type = type, leftover = Ints(e, "leftover"), leftoverTo = Int(e, "leftoverTo"), lastCapturer = Int(e, "lastCapturer"), pileCounts = Ints(e, "pileCounts"), dealer = Int(e, "dealer") };
                case "matchEnded": return new MatchEndedDto { type = type, winner = Int(e, "winner"), scores = Ints(e, "scores") };
                default: return new UnknownEventDto { type = type };
            }
        }

        // ---------- Field readers ----------

        private static bool Has(IDictionary d, string key) => d != null && d.Contains(key);

        private static object Req(IDictionary d, string key) =>
            Has(d, key) ? d[key] : throw new FormatException("missing field '" + key + "'");

        private static int ToInt(object v)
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
                default: throw new FormatException("not an integer: " + (v == null ? "null" : v.GetType().Name));
            }
        }

        private static int Int(IDictionary d, string key) => ToInt(Req(d, key));
        private static bool Bool(IDictionary d, string key) => Req(d, key) is bool b ? b : throw new FormatException("not a bool: " + key);
        private static string Str(IDictionary d, string key) => Req(d, key) as string ?? throw new FormatException("not a string: " + key);
        private static IDictionary Map(IDictionary d, string key) => Req(d, key) as IDictionary ?? throw new FormatException("not a map: " + key);

        private static IEnumerable<object> List(IDictionary d, string key)
        {
            object v = Req(d, key);
            if (v is string || !(v is IEnumerable e)) throw new FormatException("not a list: " + key);
            return e.Cast<object>();
        }

        private static IEnumerable<IDictionary> Maps(IDictionary d, string key) =>
            List(d, key).Select(x => x as IDictionary ?? throw new FormatException("not a map in: " + key));

        private static int[] Ints(IDictionary d, string key) => List(d, key).Select(ToInt).ToArray();

        /// <summary>capturePreviews: card id as a string key → list of captured card ids ([] = a drop).</summary>
        private static Dictionary<int, int[]> Previews(IDictionary d, string key)
        {
            var map = new Dictionary<int, int[]>();
            foreach (DictionaryEntry kv in Map(d, key))
            {
                int card = int.Parse(kv.Key.ToString(), NumberStyles.None, CultureInfo.InvariantCulture);
                map[card] = ((IEnumerable)kv.Value).Cast<object>().Select(ToInt).ToArray();
            }
            return map;
        }
    }
}
