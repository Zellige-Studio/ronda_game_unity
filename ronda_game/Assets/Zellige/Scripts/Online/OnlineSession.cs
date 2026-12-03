using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Zellige.Online.Protocol;

namespace Zellige.Online
{
    public enum SessionPhase { Connecting, InRoom, Ended }

    public enum EndReason
    {
        None,
        UserLeft,
        Failed,
        MatchmakingTimeout,
        ReadyTimeout,
        MatchOver,
        ServerClosed,
        ServerShutdown,
        ProtocolError,
        ConnectionLost
    }

    /// <summary>One message for the screen, in arrival order. <see cref="Closed"/> is the last one.</summary>
    public struct ServerMessage
    {
        public const string Closed = "closed";
        public string Type;
        public object Body;
    }

    /// <summary>
    /// One online session: authenticate, matchmake, then one room until it closes. It survives the
    /// Lobby → Game scene change, so messages wait in <see cref="Inbox"/> until the screen that
    /// needs them takes them. Command numbering and retries are handled here; game state is not.
    /// </summary>
    public sealed class OnlineSession : IRoomListener
    {
        private const float RetrySameDelay = 0.6f;
        private const float ResultTimeout = 6f;
        private const float ResyncInterval = 2.5f;   // the server answers at most one per 2 s

        private readonly GuestIdentity identity;
        private readonly IMatchmaker matchmaker;
        private readonly CommandSequencer sequencer = new CommandSequencer();
        private readonly Func<int, Task> delay;
        private IRoomLink link;
        private bool cancelled;
        private string timeoutSeen;
        private float now, transmittedAt, retryAt = -1f, resyncAt = -100f;
        private bool resyncWanted;

        public OnlineSession(GuestIdentity identity, IMatchmaker matchmaker, string displayName, Func<int, Task> delay = null)
        {
            this.identity = identity;
            this.matchmaker = matchmaker;
            this.delay = delay ?? Task.Delay;
            DisplayName = displayName;
        }

        public string DisplayName { get; }
        public SessionPhase Phase { get; private set; } = SessionPhase.Connecting;
        public EndReason EndReason { get; private set; }
        /// <summary>Text key of the failure, with <see cref="EndReason.Failed"/>.</summary>
        public string FailureKey { get; private set; }
        public int YourSeat { get; private set; } = -1;
        /// <summary>Null until the first real state synchronisation.</summary>
        public Roster Roster { get; private set; }
        public bool MatchStarted { get; private set; }
        public MatchFinishedMsg Result { get; private set; }
        public bool HasPendingCommand => sequencer.Pending != null;
        public Queue<ServerMessage> Inbox { get; } = new Queue<ServerMessage>();

        // ---------- Connecting ----------

        public async Task Connect()
        {
            int[] backoff = { 1000, 3000 };
            for (int attempt = 0; ; attempt++)
            {
                ErrorAction action;
                try
                {
                    string joinToken = await identity.NewJoinToken();
                    if (cancelled) return;
                    IRoomLink joined = await matchmaker.Join(joinToken, DisplayName, this);
                    if (cancelled)
                    {
                        joined.Leave();
                        return;
                    }
                    link = joined;
                    if (Phase == SessionPhase.Connecting) Phase = SessionPhase.InRoom;
                    return;
                }
                catch (JoinException e)
                {
                    action = ErrorMap.ForMatchmaking(e.Code);
                    UnityEngine.Debug.LogWarning("Zellige online: " + e.Message);
                }
                catch (ApiException e)
                {
                    action = e.IsNetwork ? new ErrorAction(ErrorMap.Network) : ErrorMap.ForApi(e.Name);
                    UnityEngine.Debug.LogWarning("Zellige online: " + e.Message);
                }
                catch (Exception e)
                {
                    action = new ErrorAction(ErrorMap.Generic);
                    UnityEngine.Debug.LogException(e);
                }

                if (cancelled) return;
                if (!action.Retry || attempt >= backoff.Length)
                {
                    FailureKey = action.TextKey;
                    End(EndReason.Failed);
                    return;
                }
                await delay(backoff[attempt]);
                if (cancelled) return;
            }
        }

        /// <summary>Cancel matchmaking, or leave the room.</summary>
        public void Leave()
        {
            cancelled = true;
            link?.Leave();
            if (Phase != SessionPhase.Ended) End(EndReason.UserLeft);
        }

        // ---------- Commands ----------

        public bool SetReady(bool ready)
        {
            if (MatchStarted || Roster == null) return false;
            return Send("set_ready", new Dictionary<string, object> { { "ready", ready }, { "rosterVersion", Roster.rosterVersion } });
        }

        public bool PlayCard(int cardId) =>
            MatchStarted && Result == null && Send("play_card", new Dictionary<string, object> { { "cardId", cardId } });

        public bool Announce(int rank) =>
            MatchStarted && Result == null && Send("announce", new Dictionary<string, object> { { "rank", rank } });

        /// <summary>Asks for a fresh snapshot (sent now, or as soon as the server's limit allows).</summary>
        public void RequestResync()
        {
            resyncWanted = true;
            FlushResync();
        }

        private bool Send(string type, Dictionary<string, object> payload)
        {
            if (Phase != SessionPhase.InRoom || link == null) return false;
            PendingCommand command = sequencer.TryBegin(type, payload);
            if (command == null) return false;
            Transmit(command);
            return true;
        }

        private void Transmit(PendingCommand command)
        {
            transmittedAt = now;
            retryAt = -1f;
            link.Send(command.Type, command.Payload);
        }

        private void FlushResync()
        {
            if (!resyncWanted || link == null || Phase != SessionPhase.InRoom || !MatchStarted || now - resyncAt < ResyncInterval) return;
            resyncWanted = false;
            resyncAt = now;
            link.Send("resync", new Dictionary<string, object> { { "lastEventSeq", 0 } });
        }

        /// <summary>Drives retries. <paramref name="time"/> is real time in seconds.</summary>
        public void Tick(float time)
        {
            now = time;
            if (Phase != SessionPhase.InRoom || link == null) return;
            PendingCommand pending = sequencer.Pending;
            if (pending != null)
            {
                if (retryAt >= 0f && now >= retryAt) Transmit(pending);
                else if (retryAt < 0f && now - transmittedAt > ResultTimeout)
                {
                    // In a match a snapshot settles what happened; while waiting a same-seq retry is safe.
                    if (MatchStarted)
                    {
                        transmittedAt = now;
                        RequestResync();
                    }
                    else Transmit(pending);
                }
            }
            FlushResync();
        }

        // ---------- Room callbacks ----------

        public void OnMessage(string type, IDictionary payload)
        {
            if (Phase == SessionPhase.Ended) return;
            if (type == "matchmaking_timeout" || type == "ready_timeout")
            {
                timeoutSeen = type;
                return;
            }

            object body;
            try { body = MessageDecoder.Decode(type, payload); }
            catch (FormatException e)
            {
                UnityEngine.Debug.LogError("Zellige online: could not read " + type + ": " + e.Message);
                RequestResync();
                return;
            }

            switch (body)
            {
                case WelcomeMsg welcome:
                    YourSeat = welcome.yourSeat;
                    sequencer.Reset(welcome.yourLastSeq);
                    return;
                case CommandResultMsg result:
                    ResultAction action = sequencer.OnResult(result);
                    if (action == ResultAction.Ignore) return;
                    if (action == ResultAction.RetrySame)
                    {
                        retryAt = now + RetrySameDelay;
                        return;
                    }
                    retryAt = -1f;
                    if (action == ResultAction.Resync) RequestResync();
                    // ROSTER_CHANGED: show the newer roster; Ready is never re-sent on the player's behalf.
                    if (result.roster != null && Roster != null && result.roster.rosterVersion > Roster.rosterVersion)
                    {
                        result.roster.phase = Roster.phase;
                        result.roster.seatCount = Roster.seatCount;
                        Roster = result.roster;
                    }
                    break;
                case MatchSnapshotMsg snapshot:
                    MatchStarted = true;
                    YourSeat = snapshot.yourSeat;
                    sequencer.Reset(snapshot.yourLastSeq);
                    retryAt = -1f;
                    if (snapshot.result != null) Result = snapshot.result;
                    break;
                case MatchFinishedMsg finished:
                    Result = finished;
                    break;
                case null:
                    return;
            }
            Inbox.Enqueue(new ServerMessage { Type = type, Body = body });
        }

        public void OnRoster(Roster roster)
        {
            if (Phase == SessionPhase.Ended) return;
            if (Roster != null && roster.rosterVersion < Roster.rosterVersion) return;
            Roster = roster;
        }

        public void OnClosed(int closeCode)
        {
            if (Phase == SessionPhase.Ended) return;   // our own Leave() already ended it, whatever the code says
            UnityEngine.Debug.Log("Zellige online: room closed with code " + closeCode);
            if (Result != null) End(EndReason.MatchOver);
            else if (timeoutSeen == "matchmaking_timeout") End(EndReason.MatchmakingTimeout);
            else if (timeoutSeen == "ready_timeout") End(EndReason.ReadyTimeout);
            else if (closeCode == 4000) End(EndReason.ServerClosed);
            else if (closeCode == 4001) End(EndReason.ServerShutdown);
            else if (closeCode == 4002) End(EndReason.ProtocolError);
            else End(EndReason.ConnectionLost);
        }

        private void End(EndReason reason)
        {
            Phase = SessionPhase.Ended;
            EndReason = reason;
            retryAt = -1f;
            resyncWanted = false;
            Inbox.Enqueue(new ServerMessage { Type = ServerMessage.Closed });
        }
    }
}
