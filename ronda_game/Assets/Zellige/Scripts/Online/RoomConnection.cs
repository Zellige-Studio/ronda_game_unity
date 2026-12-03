using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Colyseus;
using Zellige.Online.Protocol;
using Zellige.Online.Schema;

namespace Zellige.Online
{
    /// <summary>What a room tells the session. All calls arrive on the main thread.</summary>
    public interface IRoomListener
    {
        void OnMessage(string type, IDictionary payload);
        /// <summary>Only ever called with a synchronised state, never with the Schema's defaults.</summary>
        void OnRoster(Roster roster);
        void OnClosed(int closeCode);
    }

    public interface IRoomLink
    {
        void Send(string type, Dictionary<string, object> payload);
        /// <summary>A consented leave. The SDK reports it with the same close code (4000) as a server removal.</summary>
        void Leave();
    }

    /// <summary>A failed matchmaking call with the server's numeric code (0 = no answer).</summary>
    public sealed class JoinException : Exception
    {
        public int Code { get; }

        public JoinException(int code, string message) : base(message)
        {
            Code = code;
        }
    }

    public interface IMatchmaker
    {
        Task<IRoomLink> Join(string joinToken, string displayName, IRoomListener listener);
    }

    /// <summary>The Colyseus SDK adapter: matchmaking and one room.</summary>
    public sealed class ColyseusMatchmaker : IMatchmaker
    {
        public const string RoomName = "ronda_1v1";
        public const int ProtocolVersion = 1;

        private static readonly string[] MessageTypes =
        {
            "welcome", "presence", "command_result", "match_snapshot", "match_events",
            "turn_options", "match_finished", "matchmaking_timeout", "ready_timeout"
        };

        private readonly string serverUrl;

        public ColyseusMatchmaker(string serverUrl)
        {
            this.serverUrl = serverUrl;
        }

        public async Task<IRoomLink> Join(string joinToken, string displayName, IRoomListener listener)
        {
            var client = new Client(serverUrl);
            var options = new Dictionary<string, object>
            {
                { "protocolVersion", ProtocolVersion },
                { "displayName", displayName },
                { "visibility", "public" }
            };

            Room<RondaRoomState> room;
            client.Http.AuthToken = joinToken;
            try
            {
                room = await client.JoinOrCreate<RondaRoomState>(RoomName, options);
            }
            catch (HttpException e)
            {
                throw new JoinException(e.StatusCode, "matchmaking failed with code " + e.StatusCode);
            }
            catch (MatchMakeException e)
            {
                throw new JoinException(e.Code, "matchmaking failed with code " + e.Code);
            }
            catch (Exception e)
            {
                throw new JoinException(0, "matchmaking failed: " + e.GetType().Name);
            }
            finally
            {
                client.Http.AuthToken = null;   // only after the call has returned
            }

            return new Link(room, listener);
        }

        private sealed class Link : IRoomLink
        {
            private readonly Room<RondaRoomState> room;
            private bool left;

            public Link(Room<RondaRoomState> room, IRoomListener listener)
            {
                this.room = room;
                room.Reconnection.Enabled = false;   // M2.4 has no reconnection: any close ends the room

                foreach (string type in MessageTypes)
                {
                    string messageType = type;
                    room.OnMessage<Dictionary<string, object>>(messageType, payload => listener.OnMessage(messageType, payload));
                }
                room.OnStateChange += (state, isFirst) => Publish(state, listener);
                room.OnLeave += code => listener.OnClosed(code);
                Publish(room.State, listener);   // the first state may already be here
            }

            private static void Publish(RondaRoomState state, IRoomListener listener)
            {
                // Before the first synchronisation the Schema object holds defaults (seatCount 0, version 0).
                if (state == null || state.seatCount == 0 || state.rosterVersion < 1 || state.seats == null || state.seats.Count == 0) return;
                var roster = new Roster { phase = state.phase, rosterVersion = (int)state.rosterVersion, seatCount = state.seatCount };
                state.seats.ForEach((index, seat) => roster.seats.Add(new RosterSeat
                { seat = seat.seat, displayName = seat.displayName, connected = seat.connected, ready = seat.ready }));
                listener.OnRoster(roster);
            }

            public async void Send(string type, Dictionary<string, object> payload)
            {
                if (left) return;
                try { await room.Send(type, payload); }
                catch (Exception e) { UnityEngine.Debug.LogWarning("Zellige online: send " + type + " failed: " + e.GetType().Name); }
            }

            public async void Leave()
            {
                if (left) return;
                left = true;
                try { await room.Leave(true); }
                catch (Exception e) { UnityEngine.Debug.LogWarning("Zellige online: leave failed: " + e.GetType().Name); }
            }
        }
    }
}
