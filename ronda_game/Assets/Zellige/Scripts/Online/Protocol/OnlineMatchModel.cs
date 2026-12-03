using System;
using System.Collections.Generic;

namespace Zellige.Online.Protocol
{
    public enum BatchCheck
    {
        /// <summary>Every event was already applied.</summary>
        Duplicate,
        /// <summary>Events are missing before this batch: resync.</summary>
        Gap,
        /// <summary>Apply the events from the returned index on.</summary>
        Apply
    }

    /// <summary>
    /// What this player knows about the online match, built only from the server's snapshot,
    /// events and options. It contains no Ronda rules: it never decides what is legal, what is
    /// captured or who scores.
    /// </summary>
    public sealed class OnlineMatchModel
    {
        public int Seat { get; private set; }
        public int Dealer { get; private set; }
        public int CurrentPlayer { get; private set; } = -1;
        public int DeckRound { get; private set; }
        public int StockCount { get; private set; }
        public int EventSeq { get; private set; }
        public int[] Scores { get; private set; } = { 0, 0 };
        public int[] PileCounts { get; private set; } = { 0, 0 };
        public int[] HandCounts { get; private set; } = { 0, 0 };
        public string[] Names { get; private set; } = { "", "" };
        public List<int> Table { get; } = new List<int>();
        public List<int> Hand { get; } = new List<int>();
        public List<int> LegalCards { get; } = new List<int>();
        public List<int> AnnounceableRanks { get; } = new List<int>();
        public Dictionary<int, int[]> CapturePreviews { get; private set; } = new Dictionary<int, int[]>();
        public bool Loaded { get; private set; }

        public int OpponentSeat => 1 - Seat;
        public bool IsMyTurn => Loaded && CurrentPlayer == Seat;

        public void Load(MatchSnapshotMsg s)
        {
            Seat = s.yourSeat;
            Dealer = s.dealer;
            CurrentPlayer = s.currentPlayer;
            DeckRound = s.deckRound;
            StockCount = s.stockCount;
            EventSeq = s.eventSeq;
            Scores = (int[])s.scores.Clone();
            PileCounts = (int[])s.pileCounts.Clone();
            HandCounts = (int[])s.handCounts.Clone();
            if (s.seatNames != null && s.seatNames.Length == 2) Names = (string[])s.seatNames.Clone();
            Replace(Table, s.table);
            Replace(Hand, s.yourHand);
            SetOptions(s.legalCardIds, s.announceableRanks, s.capturePreviews);
            Loaded = true;
        }

        public BatchCheck Check(MatchEventsMsg m, out int firstNewIndex)
        {
            firstNewIndex = 0;
            if (m.toSeq <= EventSeq) return BatchCheck.Duplicate;
            if (!Loaded || m.fromSeq > EventSeq + 1) return BatchCheck.Gap;
            firstNewIndex = EventSeq + 1 - m.fromSeq;
            return BatchCheck.Apply;
        }

        /// <summary>Applies the next event (sequence number <see cref="EventSeq"/> + 1).</summary>
        public void Apply(GameEventDto e)
        {
            EventSeq++;
            switch (e)
            {
                case DeckStartedDto d:
                    DeckRound = d.deckRound;
                    Dealer = d.dealer;
                    Table.Clear();
                    Hand.Clear();
                    PileCounts = new[] { 0, 0 };
                    HandCounts = new[] { 0, 0 };
                    StockCount = 40;
                    break;
                case DealStartedDto d:
                    Replace(Hand, d.yourHand);
                    HandCounts = (int[])d.handCounts.Clone();
                    StockCount = d.stockRemaining;
                    ClearOptions();
                    break;
                case TurnStartedDto t:
                    CurrentPlayer = t.seat;
                    break;
                case CardPlayedDto p:
                    HandCounts[p.seat] = Math.Max(0, HandCounts[p.seat] - 1);
                    if (p.seat == Seat) Hand.Remove(p.card);
                    if (p.isCapture)
                    {
                        foreach (int card in p.captured) Table.Remove(card);
                        PileCounts[p.seat] += 1 + p.captured.Length;
                    }
                    else Table.Add(p.card);
                    ClearOptions();
                    break;
                case ScoreAwardedDto s:
                    Scores[s.seat] = s.newScore;
                    break;
                case DeckTalliedDto t:
                    Table.Clear();
                    PileCounts = (int[])t.pileCounts.Clone();
                    break;
                case MatchEndedDto m:
                    Scores = (int[])m.scores.Clone();
                    CurrentPlayer = -1;
                    ClearOptions();
                    break;
            }
        }

        /// <summary>Options older than the applied events are stale and ignored.</summary>
        public bool Apply(TurnOptionsMsg t)
        {
            if (!Loaded || t.eventSeq < EventSeq) return false;
            SetOptions(t.legalCardIds, t.announceableRanks, t.capturePreviews);
            return true;
        }

        /// <summary>Called when a command is sent, so the same option cannot be used twice.</summary>
        public void ClearOptions()
        {
            LegalCards.Clear();
            AnnounceableRanks.Clear();
            CapturePreviews = new Dictionary<int, int[]>();
        }

        private void SetOptions(int[] legal, int[] ranks, Dictionary<int, int[]> previews)
        {
            Replace(LegalCards, legal);
            Replace(AnnounceableRanks, ranks);
            CapturePreviews = previews ?? new Dictionary<int, int[]>();
        }

        private static void Replace(List<int> list, int[] values)
        {
            list.Clear();
            if (values != null) list.AddRange(values);
        }
    }
}
