using System.Collections.Generic;

// Server → client messages of contract 1.1.0. Field names are the wire names.
// Filled by MessageDecoder (plain construction, no reflection).
namespace Zellige.Online.Protocol
{
    public sealed class WelcomeMsg
    {
        public int protocolVersion, rulesetVersion, yourSeat, seatCount, yourLastSeq;
        public string roomId, visibility, phase;
    }

    public sealed class PresenceMsg
    {
        public int seat;
        public string status;
    }

    public sealed class SealedDto
    {
        public int rank;
        public string kind;
    }

    /// <summary>One seat of the lobby roster (room state, or the roster of ROSTER_CHANGED).</summary>
    public sealed class RosterSeat
    {
        public int seat;
        public string displayName;
        public bool connected, ready;
    }

    public sealed class Roster
    {
        public string phase = "Waiting";
        public int rosterVersion, seatCount;
        public List<RosterSeat> seats = new List<RosterSeat>();
    }

    public sealed class CommandResultMsg
    {
        public int seq;
        public bool ok;
        public string code;          // absent when ok
        public int? expectedSeq;     // SEQ_GAP only
        public SealedDto @sealed;    // successful announce only
        public Roster roster;        // ROSTER_CHANGED only
    }

    public sealed class TurnOptionsMsg
    {
        public int eventSeq;
        public int[] legalCardIds, announceableRanks;
        public Dictionary<int, int[]> capturePreviews;
    }

    public sealed class MatchFinishedMsg
    {
        public string reason;
        public int winnerSeat, finalEventSeq;
        public int[] scores;
        public bool IsNormal => reason == "normal";
    }

    public sealed class MatchSnapshotMsg
    {
        public int eventSeq, yourLastSeq, yourSeat, dealer, currentPlayer, deckRound, dealNumber, stockCount;
        public string phase;
        public bool announceWindowOpen;
        public int[] scores, pileCounts, table, yourHand, handCounts, legalCardIds, announceableRanks;
        public SealedDto[] yourSealedAnnouncements;
        public string[] seatNames;   // seats[i].displayName
        public Dictionary<int, int[]> capturePreviews;
        public MatchFinishedMsg result;   // only once the match has ended
    }

    public sealed class MatchEventsMsg
    {
        public int fromSeq, toSeq;
        public List<GameEventDto> events;
    }

    public abstract class GameEventDto { public string type; }
    public sealed class DeckStartedDto : GameEventDto { public int deckRound, dealer; }
    public sealed class DealStartedDto : GameEventDto { public int dealNumber, stockRemaining; public int[] yourHand, handCounts; }
    public sealed class TurnStartedDto : GameEventDto { public int seat; }
    public sealed class CardPlayedDto : GameEventDto { public int seat, card; public int[] captured; public bool isCapture; }
    public sealed class AnnouncementDto { public int seat, rank, value, count; public bool isTringla; }
    public sealed class AnnouncementsResolvedDto : GameEventDto { public AnnouncementDto[] announcements; public int winner; }
    public sealed class ScoreAwardedDto : GameEventDto { public int seat, points, requested, newScore; public string reason; }
    public sealed class DeckTalliedDto : GameEventDto { public int[] leftover, pileCounts; public int leftoverTo, lastCapturer, dealer; }
    public sealed class MatchEndedDto : GameEventDto { public int winner; public int[] scores; }
    /// <summary>An event type this client does not know. It still counts as one sequence number.</summary>
    public sealed class UnknownEventDto : GameEventDto { }
}
