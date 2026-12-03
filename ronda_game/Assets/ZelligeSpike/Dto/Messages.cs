using System.Collections.Generic;
using UnityEngine.Scripting;

// U-2 spike: typed DTOs for the server → client messages of contract 1.1.0. Field names are the
// wire names (camelCase). Used two ways in the spike:
//  1. PayloadDecoder maps a decoded msgpack dictionary into them (the path the live client uses);
//  2. the fixture check also asks the SDK's msgpack serializer to fill them directly (typed path),
//     so the report can say which path is safe under IL2CPP.
namespace Zellige.Spike.Dto
{
    [Preserve] public sealed class WelcomeMsg
    {
        [Preserve] public WelcomeMsg() { }
        public int protocolVersion; public int rulesetVersion; public string roomId; public int yourSeat;
        public int seatCount; public string visibility; public string phase; public int yourLastSeq;
    }

    [Preserve] public sealed class PresenceMsg
    {
        [Preserve] public PresenceMsg() { }
        public int seat; public string status;
    }

    [Preserve] public sealed class SealedDto
    {
        [Preserve] public SealedDto() { }
        public int rank; public string kind;
    }

    [Preserve] public sealed class RosterSeatDto
    {
        [Preserve] public RosterSeatDto() { }
        public int seat; public string displayName; public bool connected; public bool ready;
    }

    [Preserve] public sealed class RosterDto
    {
        [Preserve] public RosterDto() { }
        public int rosterVersion; public RosterSeatDto[] seats;
    }

    [Preserve] public sealed class CommandResultMsg
    {
        [Preserve] public CommandResultMsg() { }
        public int seq; public bool ok;
        public string code;          // absent unless ok == false
        public int? expectedSeq;     // only with SEQ_GAP
        public SealedDto @sealed;    // only on a successful announce
        public RosterDto roster;     // only with ROSTER_CHANGED
    }

    [Preserve] public sealed class TurnOptionsMsg
    {
        [Preserve] public TurnOptionsMsg() { }
        public int eventSeq; public int[] legalCardIds; public int[] announceableRanks;
        public Dictionary<int, int[]> capturePreviews;   // wire keys are strings; converted
    }

    [Preserve] public sealed class MatchFinishedMsg
    {
        [Preserve] public MatchFinishedMsg() { }
        public string reason; public int winnerSeat; public int[] scores; public int finalEventSeq;
    }

    [Preserve] public sealed class SnapshotSeatDto
    {
        [Preserve] public SnapshotSeatDto() { }
        public string displayName; public bool connected; public int? graceRemainingMs;
    }

    [Preserve] public sealed class MatchSnapshotMsg
    {
        [Preserve] public MatchSnapshotMsg() { }
        public int eventSeq; public int yourLastSeq; public string phase; public int yourSeat; public int dealer;
        public int currentPlayer; public int deckRound; public int dealNumber; public int[] scores; public int[] pileCounts;
        public int stockCount; public int[] table; public int[] yourHand; public int[] handCounts; public bool announceWindowOpen;
        public SealedDto[] yourSealedAnnouncements; public SnapshotSeatDto[] seats; public int[] legalCardIds;
        public int[] announceableRanks; public Dictionary<int, int[]> capturePreviews;
        public MatchFinishedMsg result;   // present once the match has ended
    }

    [Preserve] public sealed class MatchEventsMsg
    {
        [Preserve] public MatchEventsMsg() { }
        public int fromSeq; public int toSeq; public List<GameEventDto> events;
    }

    // ---- Projected events (contract §6.3; server src/protocol/dto.ts) ----

    [Preserve] public abstract class GameEventDto { public string type; }
    [Preserve] public sealed class DeckStartedDto : GameEventDto { [Preserve] public DeckStartedDto() { } public int deckRound; public int dealer; }
    [Preserve] public sealed class DealStartedDto : GameEventDto { [Preserve] public DealStartedDto() { } public int dealNumber; public int[] yourHand; public int[] handCounts; public int stockRemaining; }
    [Preserve] public sealed class TurnStartedDto : GameEventDto { [Preserve] public TurnStartedDto() { } public int seat; }
    [Preserve] public sealed class CardPlayedDto : GameEventDto { [Preserve] public CardPlayedDto() { } public int seat; public int card; public int[] captured; public bool isCapture; }
    [Preserve] public sealed class AnnouncementDto { [Preserve] public AnnouncementDto() { } public int seat; public int rank; public bool isTringla; public int value; public int count; }
    [Preserve] public sealed class AnnouncementsResolvedDto : GameEventDto { [Preserve] public AnnouncementsResolvedDto() { } public AnnouncementDto[] announcements; public int winner; }
    [Preserve] public sealed class ScoreAwardedDto : GameEventDto { [Preserve] public ScoreAwardedDto() { } public int seat; public int points; public int requested; public string reason; public int newScore; }
    [Preserve] public sealed class DeckTalliedDto : GameEventDto { [Preserve] public DeckTalliedDto() { } public int[] leftover; public int leftoverTo; public int lastCapturer; public int[] pileCounts; public int dealer; }
    [Preserve] public sealed class MatchEndedDto : GameEventDto { [Preserve] public MatchEndedDto() { } public int winner; public int[] scores; }
    /// <summary>An event type this client does not know: kept (with its raw fields) and skipped, never a crash.</summary>
    [Preserve] public sealed class UnknownEventDto : GameEventDto { [Preserve] public UnknownEventDto() { } public SortedDictionary<string, object> raw; }

    // ---- Typed-path probes: what the SDK's own msgpack serializer produces when asked for a class ----

    [Preserve] public sealed class TypedTurnOptionsProbe
    {
        [Preserve] public TypedTurnOptionsProbe() { }
        public int eventSeq; public int[] legalCardIds; public int[] announceableRanks; public Dictionary<string, int[]> capturePreviews;
    }
}
