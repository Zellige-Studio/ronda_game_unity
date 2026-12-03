using System.Collections.Generic;

namespace Zellige.Online.Protocol
{
    public sealed class PendingCommand
    {
        public string Type;
        public int Seq;
        public Dictionary<string, object> Payload;   // includes "seq"; a retry re-sends it unchanged
    }

    public enum ResultAction
    {
        /// <summary>Not the pending command: nothing to do.</summary>
        Ignore,
        /// <summary>The command is finished (accepted, or rejected with a cached code).</summary>
        Completed,
        /// <summary>RATE_LIMITED: re-send the same command, same seq, a moment later.</summary>
        RetrySame,
        /// <summary>The counters disagree: resync.</summary>
        Resync
    }

    /// <summary>
    /// The per-seat command counter of contract §6.1: set_ready, play_card and announce share it,
    /// at most one command is unacknowledged, and uncached rejections do not consume the number.
    /// </summary>
    public sealed class CommandSequencer
    {
        private int lastSeq;

        public PendingCommand Pending { get; private set; }

        /// <summary>From welcome.yourLastSeq or a snapshot's yourLastSeq. Any pending command is dropped.</summary>
        public void Reset(int yourLastSeq)
        {
            lastSeq = yourLastSeq;
            Pending = null;
        }

        /// <summary>Null while another command is unacknowledged.</summary>
        public PendingCommand TryBegin(string type, Dictionary<string, object> payload)
        {
            if (Pending != null) return null;
            int seq = lastSeq + 1;
            var full = new Dictionary<string, object>(payload) { ["seq"] = seq };
            Pending = new PendingCommand { Type = type, Seq = seq, Payload = full };
            return Pending;
        }

        public ResultAction OnResult(CommandResultMsg result)
        {
            if (Pending == null || result.seq != Pending.Seq) return ResultAction.Ignore;
            switch (result.code)
            {
                case "RATE_LIMITED":
                    return ResultAction.RetrySame;
                case "SEQ_GAP":
                    if (result.expectedSeq.HasValue) lastSeq = result.expectedSeq.Value - 1;
                    Pending = null;
                    return ResultAction.Resync;
                case "SEQ_CONFLICT":
                case "COMMAND_LIMIT":
                    Pending = null;
                    return ResultAction.Resync;
                default:
                    lastSeq = Pending.Seq;
                    Pending = null;
                    return ResultAction.Completed;
            }
        }
    }
}
