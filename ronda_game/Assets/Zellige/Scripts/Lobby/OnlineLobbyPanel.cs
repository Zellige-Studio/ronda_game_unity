using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zellige.App;
using Zellige.Online;
using Zellige.Online.Protocol;
using Zellige.UI;

namespace Zellige.Lobby
{
    /// <summary>
    /// The 1 vs 1 waiting room on the Lobby screen: matchmaking status, both players with their
    /// Ready states, Ready and Leave. It shows what the session knows and never presses Ready by
    /// itself. When the server starts the match it loads the Game scene, leaving the match messages
    /// in the session's inbox for the match screen.
    /// </summary>
    public sealed class OnlineLobbyPanel : MonoBehaviour
    {
        [SerializeField] private GameObject overlay;
        [SerializeField] private TextMeshProUGUI status;
        [SerializeField] private TextMeshProUGUI[] seatNames;
        [SerializeField] private TextMeshProUGUI[] seatStates;
        [SerializeField] private Button readyButton;
        [SerializeField] private TextMeshProUGUI readyLabel;
        [SerializeField] private Button leaveButton;
        [SerializeField] private TextMeshProUGUI leaveLabel;
        [SerializeField] private Button retryButton;

        private OnlineSession session;
        private int shownVersion;
        private bool rosterChanged;
        private bool wasReady;

        public bool IsOpen => overlay != null && overlay.activeSelf;
        public Button ReadyButton => readyButton;
        public Button LeaveButton => leaveButton;
        public Button RetryButton => retryButton;
        public string StatusText => status.text;

        private void Awake()
        {
            readyButton.onClick.AddListener(PressReady);
            leaveButton.onClick.AddListener(Close);
            retryButton.onClick.AddListener(StartSearch);
            overlay.SetActive(false);
        }

        public void Open()
        {
            overlay.SetActive(true);
            StartSearch();
        }

        /// <summary>Cancel matchmaking or leave the room, and return to Home.</summary>
        public void Close()
        {
            OnlineService.EndSession();
            session = null;
            overlay.SetActive(false);
        }

        private void StartSearch()
        {
            shownVersion = 0;
            rosterChanged = false;
            wasReady = false;
            session = OnlineService.StartSession(AppData.Store.Profile.DisplayName);
            Render();
        }

        private void PressReady()
        {
            RosterSeat me = Seat(session?.YourSeat ?? -1);
            if (me == null) return;
            if (session.SetReady(!me.ready)) rosterChanged = false;
            Render();
        }

        private void Update()
        {
            if (!IsOpen || session == null) return;

            while (session.Inbox.Count > 0)
            {
                // The match messages stay queued for the Game scene.
                if (session.Inbox.Peek().Type == "match_snapshot") break;
                ServerMessage message = session.Inbox.Dequeue();
                if (message.Body is CommandResultMsg result && result.code == "ROSTER_CHANGED") rosterChanged = true;
            }

            Render();
            if (session.MatchStarted && session.Phase == SessionPhase.InRoom) SceneNavigator.OpenOnlineMatch();
        }

        private RosterSeat Seat(int seat) => session?.Roster?.seats.Find(s => s.seat == seat);

        private void Render()
        {
            Roster roster = session.Roster;
            if (roster != null && roster.rosterVersion != shownVersion)
            {
                // A join or leave reset everyone to Not Ready. If this player had pressed Ready, say so.
                if (wasReady) rosterChanged = true;
                shownVersion = roster.rosterVersion;
            }

            bool ended = session.Phase == SessionPhase.Ended;
            RosterSeat me = ended ? null : Seat(session.YourSeat);
            RosterSeat other = ended ? null : roster?.seats.Find(s => s.seat != session.YourSeat);

            seatNames[0].text = (me != null ? me.displayName : session.DisplayName) + " " + TextCatalog.Get(TextKeys.OnlineYou);
            seatStates[0].text = me == null ? "" : ReadyText(me);
            seatStates[0].color = me != null && me.ready ? Palette.Gold : Palette.Silver;
            seatNames[1].text = other != null ? other.displayName : TextCatalog.Get(TextKeys.OnlineEmptySeat);
            seatStates[1].text = other == null ? "" : ReadyText(other);
            seatStates[1].color = other != null && other.ready ? Palette.Gold : Palette.Silver;

            wasReady = me != null && me.ready;
            status.text = TextCatalog.Get(StatusKey(me, other));

            readyButton.gameObject.SetActive(!ended);
            readyButton.interactable = me != null && !session.MatchStarted && !session.HasPendingCommand;
            readyLabel.text = TextCatalog.Get(me != null && me.ready ? TextKeys.OnlineButtonNotReady : TextKeys.OnlineButtonReady);
            retryButton.gameObject.SetActive(ended);
            leaveLabel.text = TextCatalog.Get(me == null ? TextKeys.OnlineButtonCancel : TextKeys.OnlineButtonLeave);
        }

        private static string ReadyText(RosterSeat seat) =>
            TextCatalog.Get(seat.ready ? TextKeys.OnlineSeatReady : TextKeys.OnlineSeatNotReady);

        private string StatusKey(RosterSeat me, RosterSeat other)
        {
            if (session.Phase == SessionPhase.Ended) return EndKey(session);
            if (session.MatchStarted) return TextKeys.OnlineStarting;
            if (me == null) return TextKeys.OnlineConnecting;
            if (other == null) return TextKeys.OnlineWaiting;
            if (me.ready) return TextKeys.OnlineWaitingOpponentReady;
            return rosterChanged ? TextKeys.OnlineRosterChanged : TextKeys.OnlineOpponentFound;
        }

        private static string EndKey(OnlineSession ended)
        {
            switch (ended.EndReason)
            {
                case EndReason.Failed: return ended.FailureKey;
                case EndReason.MatchmakingTimeout: return TextKeys.OnlineEndMatchmakingTimeout;
                case EndReason.ReadyTimeout: return TextKeys.OnlineEndReadyTimeout;
                case EndReason.ServerShutdown: return TextKeys.OnlineEndShutdown;
                case EndReason.ProtocolError: return TextKeys.OnlineEndProtocol;
                case EndReason.ConnectionLost: return TextKeys.OnlineEndConnectionLost;
                default: return TextKeys.OnlineEndServerClosed;
            }
        }

        // ---------- Building ----------

        public static OnlineLobbyPanel Build(Transform canvasRoot)
        {
            RectTransform root = UiKit.Rect("Online Panel", canvasRoot, Vector2.zero, Vector2.zero);
            root.gameObject.SetActive(false);   // so Awake runs only once every reference is set
            UiKit.Stretch(root);
            var panel = root.gameObject.AddComponent<OnlineLobbyPanel>();

            Image dim = UiKit.Image("Overlay", root, Vector2.zero, Vector2.zero, null, new Color(0.02f, 0.04f, 0.1f, 0.88f));
            UiKit.Stretch(dim.rectTransform);
            dim.raycastTarget = true;   // blocks the mode cards behind
            panel.overlay = dim.gameObject;

            Sprite sprite = SpriteLibrary.Get("UI/ui_dialog") ?? SpriteLibrary.Get("UI/ui_panel");
            Image body = UiKit.Image("Panel", dim.transform, Vector2.zero, new Vector2(1040f, 720f), sprite, Palette.NavyLight, 1f);
            Transform t = body.transform;

            TextMeshProUGUI title = UiKit.Text("Title", t, new Vector2(0f, 270f), new Vector2(940f, 80f), "", 58f, Palette.Gold);
            title.fontStyle = FontStyles.Bold;
            LocalizedText.Attach(title, TextKeys.OnlineTitle);
            panel.status = UiKit.Text("Status", t, new Vector2(0f, 180f), new Vector2(940f, 90f), "", 34f, Palette.Ivory);

            panel.seatNames = new TextMeshProUGUI[2];
            panel.seatStates = new TextMeshProUGUI[2];
            for (int i = 0; i < 2; i++)
            {
                float y = i == 0 ? 60f : -60f;
                Image row = UiKit.Image("Seat Row " + i, t, new Vector2(0f, y), new Vector2(860f, 100f),
                    SpriteLibrary.Get("UI/ui_score_capsule"), Palette.NavyDeep);
                panel.seatNames[i] = UiKit.Text("Name", row.transform, new Vector2(-110f, 0f), new Vector2(520f, 70f), "", 38f,
                    Palette.Ivory, TextAlignmentOptions.Left);
                panel.seatNames[i].richText = false;   // names come from other players
                panel.seatNames[i].enableWordWrapping = false;
                panel.seatNames[i].overflowMode = TextOverflowModes.Ellipsis;
                panel.seatStates[i] = UiKit.Text("State", row.transform, new Vector2(270f, 0f), new Vector2(240f, 70f), "", 32f,
                    Palette.Silver, TextAlignmentOptions.Right);
                panel.seatStates[i].fontStyle = FontStyles.Bold;
            }

            panel.leaveButton = UiKit.Button("Leave Button", t, new Vector2(-220f, -230f), new Vector2(360f, 100f),
                TextCatalog.Get(TextKeys.OnlineButtonCancel), out panel.leaveLabel, primary: false);
            panel.readyButton = UiKit.Button("Ready Button", t, new Vector2(220f, -230f), new Vector2(360f, 100f),
                TextCatalog.Get(TextKeys.OnlineButtonReady), out panel.readyLabel);
            panel.retryButton = UiKit.Button("Retry Button", t, new Vector2(220f, -230f), new Vector2(360f, 100f),
                "", out TextMeshProUGUI retryLabel);
            LocalizedText.Attach(retryLabel, TextKeys.OnlineButtonRetry);
            panel.retryButton.gameObject.SetActive(false);

            dim.gameObject.SetActive(false);
            root.gameObject.SetActive(true);
            return panel;
        }
    }
}
