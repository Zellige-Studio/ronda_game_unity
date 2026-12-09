using System.Collections.Generic;

namespace Zellige.App
{
    /// <summary>
    /// Stable keys for user-facing text (D8). Data and logic code return keys, never English
    /// sentences; the UI turns a key into text through <see cref="TextCatalog"/>. Adding a
    /// language later means adding one table, not editing every screen.
    ///
    /// Naming: lower case, dot-separated, "area.item". Keys are never renamed once shipped
    /// (a future translation file would be keyed by them).
    ///
    /// L1 only adds the keys used by the data layer. Screen texts are added with their screens
    /// (L2 onwards). The existing match screen texts are not migrated in L1.
    /// </summary>
    public static class TextKeys
    {
        // Game modes (D1)
        public const string ModeVsComputer = "mode.vs_computer";
        public const string ModeOnline1v1 = "mode.online_1v1";
        public const string ModeOnline2v2 = "mode.online_2v2";
        public const string ModeUnknown = "mode.unknown";
        public const string ModeComingSoon = "mode.coming_soon";
        public const string ModeNotAvailable = "mode.not_available";

        // Completed-match outcomes (D6: abandoned is not an outcome)
        public const string OutcomeVictory = "outcome.victory";
        public const string OutcomeDefeat = "outcome.defeat";

        // Profile name validation
        public const string NameEmpty = "profile.name.error.empty";
        public const string NameTooLong = "profile.name.error.too_long";
        public const string NameInvalidCharacters = "profile.name.error.invalid_characters";
        public const string ProfileDefaultName = "profile.name.default";
        public const string ProfileSavedOnDevice = "profile.saved_on_device";

        // Settings
        public const string SettingSound = "settings.sound";
        public const string SettingCardPlay = "settings.card_play";
        public const string CardPlayTwoStep = "settings.card_play.two_step";
        public const string CardPlayOneTap = "settings.card_play.one_tap";

        // Saved-data recovery notices
        public const string DataRecovered = "data.recovered";
        public const string DataNotSaved = "data.not_saved";

        // Lobby Home (L2)
        public const string LobbyTitle = "lobby.title";
        public const string LobbySubtitle = "lobby.subtitle";
        public const string ModeVsComputerDetail = "mode.vs_computer.detail";
        public const string ModeOnline1v1Detail = "mode.online_1v1.detail";
        public const string ModeOnline2v2Detail = "mode.online_2v2.detail";
        public const string ModePlay = "mode.play";
        public const string ModeVersus = "mode.versus";

        // Leaving a match (D5) and the result screen (D4)
        public const string LeaveTitle = "leave.title";
        public const string LeaveMessage = "leave.message";
        public const string LeaveCancel = "leave.cancel";
        public const string LeaveConfirm = "leave.confirm";
        public const string ResultLobby = "result.lobby";

        // Online 1 vs 1: lobby panel
        public const string OnlineTitle = "online.title";
        public const string OnlineConnecting = "online.status.connecting";
        public const string OnlineWaiting = "online.status.waiting";
        public const string OnlineOpponentFound = "online.status.opponent_found";
        public const string OnlineWaitingOpponentReady = "online.status.waiting_opponent_ready";
        public const string OnlineStarting = "online.status.starting";
        public const string OnlineRosterChanged = "online.status.roster_changed";
        public const string OnlineEmptySeat = "online.seat.empty";
        public const string OnlineYou = "online.seat.you";
        public const string OnlineSeatReady = "online.seat.ready";
        public const string OnlineSeatNotReady = "online.seat.not_ready";
        public const string OnlineButtonReady = "online.button.ready";
        public const string OnlineButtonNotReady = "online.button.not_ready";
        public const string OnlineButtonCancel = "online.button.cancel";
        public const string OnlineButtonLeave = "online.button.leave";
        public const string OnlineButtonRetry = "online.button.retry";

        // Online 1 vs 1: how a session ended, and errors (see ErrorMap)
        public const string OnlineEndMatchmakingTimeout = "online.end.matchmaking_timeout";
        public const string OnlineEndReadyTimeout = "online.end.ready_timeout";
        public const string OnlineEndServerClosed = "online.end.server_closed";
        public const string OnlineEndShutdown = "online.end.shutdown";
        public const string OnlineEndProtocol = "online.end.protocol";
        public const string OnlineEndConnectionLost = "online.end.connection_lost";

        // Online 1 vs 1: match screen. The target is the server ruleset's, which it does not send.
        public const string OnlineTarget = "online.match.target";
    }

    /// <summary>English, the initial release language (D8).</summary>
    internal static class EnglishText
    {
        public static readonly Dictionary<string, string> Table = new Dictionary<string, string>
        {
            { TextKeys.ModeVsComputer, "Me vs Computer" },
            { TextKeys.ModeOnline1v1, "1 vs 1" },
            { TextKeys.ModeOnline2v2, "2 vs 2" },
            { TextKeys.ModeUnknown, "Unknown mode" },
            { TextKeys.ModeComingSoon, "Coming Soon" },
            { TextKeys.ModeNotAvailable, "This mode is not available yet." },

            { TextKeys.OutcomeVictory, "Victory" },
            { TextKeys.OutcomeDefeat, "Defeat" },

            { TextKeys.NameEmpty, "Please enter a name." },
            { TextKeys.NameTooLong, "Names can have at most 16 characters." },
            { TextKeys.NameInvalidCharacters, "Use letters, digits, spaces and - _ . only." },
            { TextKeys.ProfileDefaultName, "Player" },
            { TextKeys.ProfileSavedOnDevice, "Saved on this device" },

            { TextKeys.SettingSound, "Sound effects" },
            { TextKeys.SettingCardPlay, "Card play" },
            { TextKeys.CardPlayTwoStep, "Two-step (select, then play)" },
            { TextKeys.CardPlayOneTap, "One tap" },

            { TextKeys.DataRecovered, "Some saved data could not be read and was reset." },
            { TextKeys.DataNotSaved, "Your changes could not be saved on this device." },

            { TextKeys.LobbyTitle, "ZELLIGE" },
            { TextKeys.LobbySubtitle, "Moroccan Ronda" },
            { TextKeys.ModeVsComputerDetail, "Play against Nadia · Offline" },
            { TextKeys.ModeOnline1v1Detail, "Online · Two players" },
            { TextKeys.ModeOnline2v2Detail, "Online · Two teams of two" },
            { TextKeys.ModePlay, "PLAY" },
            { TextKeys.ModeVersus, "vs" },

            { TextKeys.LeaveTitle, "Leave the match?" },
            { TextKeys.LeaveMessage, "The match will end here and cannot be resumed." },
            { TextKeys.LeaveCancel, "CANCEL" },
            { TextKeys.LeaveConfirm, "LEAVE" },
            { TextKeys.ResultLobby, "LOBBY" },

            { TextKeys.OnlineTitle, "1 vs 1 Online" },
            { TextKeys.OnlineConnecting, "Connecting..." },
            { TextKeys.OnlineWaiting, "Waiting for an opponent..." },
            { TextKeys.OnlineOpponentFound, "Opponent found. Press Ready." },
            { TextKeys.OnlineWaitingOpponentReady, "Waiting for your opponent to be ready..." },
            { TextKeys.OnlineStarting, "Starting the match..." },
            { TextKeys.OnlineRosterChanged, "The players changed. Press Ready again." },
            { TextKeys.OnlineEmptySeat, "Waiting..." },
            { TextKeys.OnlineYou, "(you)" },
            { TextKeys.OnlineSeatReady, "READY" },
            { TextKeys.OnlineSeatNotReady, "NOT READY" },
            { TextKeys.OnlineButtonReady, "READY" },
            { TextKeys.OnlineButtonNotReady, "NOT READY" },
            { TextKeys.OnlineButtonCancel, "CANCEL" },
            { TextKeys.OnlineButtonLeave, "LEAVE" },
            { TextKeys.OnlineButtonRetry, "FIND MATCH" },

            { TextKeys.OnlineEndMatchmakingTimeout, "No opponent found." },
            { TextKeys.OnlineEndReadyTimeout, "You were removed: Ready was not pressed in time." },
            { TextKeys.OnlineEndServerClosed, "The match ended." },
            { TextKeys.OnlineEndShutdown, "The server is restarting. Try again shortly." },
            { TextKeys.OnlineEndProtocol, "The server rejected this client. Please update the app." },
            { TextKeys.OnlineEndConnectionLost, "Connection lost." },

            { TextKeys.OnlineTarget, "FIRST TO 41 POINTS" },

            { "online.error.auth", "Could not sign in. Please try again." },
            { "online.error.update", "Please update the app to play online." },
            { "online.error.already_in_match", "You are still in a previous match. Try again in a few minutes." },
            { "online.error.draining", "The server is restarting. Try again shortly." },
            { "online.error.rate_limited", "Too many attempts. Please wait and try again." },
            { "online.error.room_gone", "That room is no longer available." },
            { "online.error.busy", "The server is busy. Try again later." },
            { "online.error.network", "No connection to the server. Check your internet." },
            { "online.error.generic", "Something went wrong. Please try again." },
        };
    }

    /// <summary>
    /// Looks up user-facing text by key. English only for now; the lookup is the single point
    /// where another language table would be selected later.
    /// </summary>
    public static class TextCatalog
    {
        /// <summary>The text for <paramref name="key"/>; a visible "[key]" marker when it is missing.</summary>
        public static string Get(string key)
        {
            if (key != null && EnglishText.Table.TryGetValue(key, out string text)) return text;
            return "[" + key + "]";
        }

        /// <summary>True when the key has text in the current language.</summary>
        public static bool Has(string key) => key != null && EnglishText.Table.ContainsKey(key);
    }
}
