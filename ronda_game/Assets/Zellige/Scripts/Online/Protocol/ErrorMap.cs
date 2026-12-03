namespace Zellige.Online.Protocol
{
    /// <summary>What the client does after a failed matchmaking call or HTTP call.</summary>
    public struct ErrorAction
    {
        /// <summary>Fetch a new join token and try again (at most 2 automatic retries, 1 s then 3 s).</summary>
        public bool Retry;
        /// <summary>Text key of the message shown to the player.</summary>
        public string TextKey;

        public ErrorAction(string textKey, bool retry = false)
        {
            TextKey = textKey;
            Retry = retry;
        }
    }

    /// <summary>
    /// The single table from the server's numeric codes (contract §8) to player-facing actions.
    /// The keys are resolved by the UI's text table.
    /// </summary>
    public static class ErrorMap
    {
        public const string Auth = "online.error.auth";
        public const string Update = "online.error.update";
        public const string AlreadyInMatch = "online.error.already_in_match";
        public const string Draining = "online.error.draining";
        public const string RateLimited = "online.error.rate_limited";
        public const string RoomGone = "online.error.room_gone";
        public const string Busy = "online.error.busy";
        public const string Network = "online.error.network";
        public const string Generic = "online.error.generic";

        /// <summary>A matchmaking (or room join) error code. Codes of 0 or below mean no server answer.</summary>
        public static ErrorAction ForMatchmaking(int code)
        {
            switch (code)
            {
                case 7101:
                case 7102:
                case 7103:
                case 7104:
                case 525: return new ErrorAction(Auth, true);
                case 7105: return new ErrorAction(Update);
                case 7106: return new ErrorAction(AlreadyInMatch);
                case 7107: return new ErrorAction(Draining);
                case 7108: return new ErrorAction(RateLimited);
                case 7111:
                case 7112:
                case 526: return new ErrorAction(Generic, true);
                case 522:
                case 524: return new ErrorAction(RoomGone);
                case 7113: return new ErrorAction(Busy);
                default: return new ErrorAction(code <= 0 ? Network : Generic);
            }
        }

        /// <summary>The "error" name of an /api/v1 error body.</summary>
        public static ErrorAction ForApi(string name)
        {
            switch (name)
            {
                case "AUTH_REQUIRED":
                case "AUTH_INVALID":
                case "AUTH_EXPIRED": return new ErrorAction(Auth);
                case "RATE_LIMITED": return new ErrorAction(RateLimited);
                case "TEMPORARILY_UNAVAILABLE": return new ErrorAction(Busy);
                default: return new ErrorAction(Generic);
            }
        }
    }
}
