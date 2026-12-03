using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Colyseus;
using UnityEngine;
using Zellige.Spike.Decode;
using Zellige.Spike.Dto;
using Zellige.Spike.Generated;

namespace Zellige.Spike
{
    /// <summary>U-2 spike scenario settings.</summary>
    [Serializable]
    public sealed class SpikeConfig
    {
        public string serverUrl = "http://localhost:2567";
        public string[] scenarios = { "identity", "fixtures", "match" };
        public bool reconnectionEnabled = false;   // S7: false except for the control run
        public int paceMs = 350;                    // human-like pacing between commands
        public int waitSeconds = 200;               // longest wait for a close in the close-code scenarios
        public string displayName = "UnitySpike";
    }

    /// <summary>
    /// The U-2 spike scenarios (S5–S9). Each runs the real SDK against the real server and writes
    /// its observations through <see cref="SpikeLog"/>. Nothing here knows Ronda rules: cards and
    /// ranks come only from the server's legalCardIds / announceableRanks.
    /// </summary>
    public sealed class SpikeScenarios
    {
        private readonly SpikeConfig cfg;
        private readonly SpikeHttp http;
        private readonly string outDir;
        private readonly string platform;

        public SpikeScenarios(SpikeConfig cfg, string outDir)
        {
            this.cfg = cfg;
            this.outDir = outDir;
            http = new SpikeHttp(cfg.serverUrl);
            platform = Application.isEditor ? "editor" : "android";
        }

        private static string GuestFile => Path.Combine(Application.persistentDataPath, "u2spike", "guest.json");

        // ------------------------------------------------------------------ S5

        /// <summary>The cached spike guest, refreshed when within 7 days of expiry (created only if none is cached: 5/hour/IP limit).</summary>
        private async Task<GuestCredential> Guest(bool forceRefresh = false)
        {
            GuestCredential g = File.Exists(GuestFile) ? JsonUtility.FromJson<GuestCredential>(File.ReadAllText(GuestFile)) : null;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (g == null || string.IsNullOrEmpty(g.token))
            {
                g = await http.CreateGuest(platform);
                SpikeLog.Write("guest_created", "guestId", g.guestId, "token", SpikeHttp.Redact(g.token), "expiresAt", g.expiresAt);
            }
            else if (forceRefresh || g.expiresAt - now < 7 * 86400)
            {
                string before = g.guestId;
                g = await http.RefreshGuest(g.token);
                SpikeLog.Write("guest_refreshed", "guestId", g.guestId, "token", SpikeHttp.Redact(g.token), "expiresAt", g.expiresAt);
                SpikeLog.Check(g.guestId == before, "refresh keeps the same guestId");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(GuestFile));
            File.WriteAllText(GuestFile, JsonUtility.ToJson(g));
            return g;
        }

        public async Task Identity()
        {
            GuestCredential g = await Guest(forceRefresh: true);
            SpikeLog.Check(!string.IsNullOrEmpty(g.guestId) && g.expiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "guest has id and a future expiresAt");

            string jt = await http.NewJoinToken(g.token);
            SpikeLog.Check(!string.IsNullOrEmpty(jt), "POST /session returns a join token (expiresInSeconds 600)");
            jt = null;   // never used: discarded

            var noBody = await http.Post("guest/refresh", g.token, null);
            SpikeLog.Write("neg_no_body", "status", noBody.status, "error", noBody.error);
            SpikeLog.Check(noBody.status == 400 && noBody.error == "INVALID_REQUEST", "refresh without body → 400 INVALID_REQUEST");

            var extra = await http.Post("session", g.token, "{\"x\":1}");
            SpikeLog.Write("neg_extra_key", "status", extra.status, "error", extra.error);
            SpikeLog.Check(extra.status == 400 && extra.error == "INVALID_REQUEST", "session with an extra key → 400 INVALID_REQUEST");

            var bad = await http.Post("session", "not-a-token", "{}");
            SpikeLog.Write("neg_bad_bearer", "status", bad.status, "error", bad.error);
            SpikeLog.Check(bad.status == 401 && bad.error == "AUTH_INVALID", "session with a bad bearer → 401 AUTH_INVALID");
        }

        // ------------------------------------------------------------------ S6 error codes

        private sealed class JoinOutcome
        {
            public Room<RondaRoomState> room;
            public string exception;
            public int code;
            public string body;
        }

        private async Task<JoinOutcome> TryJoin(Client client, Dictionary<string, object> options)
        {
            try
            {
                var room = await client.JoinOrCreate<RondaRoomState>("ronda_1v1", options);
                return new JoinOutcome { room = room };
            }
            catch (HttpException e) { return new JoinOutcome { exception = "HttpException", code = e.StatusCode, body = e.Body }; }
            catch (MatchMakeException e) { return new JoinOutcome { exception = "MatchMakeException", code = e.Code, body = e.Message }; }
            catch (Exception e) { return new JoinOutcome { exception = e.GetType().Name + ": " + e.Message }; }
        }

        private Dictionary<string, object> Options(object protocolVersion = null, object displayName = null, string visibility = "public") =>
            new Dictionary<string, object>
            {
                { "protocolVersion", protocolVersion ?? 1 },
                { "displayName", displayName ?? cfg.displayName },
                { "visibility", visibility },
            };

        private void ExpectCode(string label, JoinOutcome o, int code, string name)
        {
            SpikeLog.Write("error_case", "case", label, "exception", o.exception, "code", o.code, "body", o.body);
            SpikeLog.Check(o.room == null && o.code == code && (o.body ?? "").Contains(name), label + " → " + code + " " + name + " (code from the SDK exception, body has the name)");
        }

        public async Task ErrorCodes()
        {
            GuestCredential g = await Guest();
            var client = new Client(cfg.serverUrl);

            // 6-3a no token
            client.Http.AuthToken = null;
            ExpectCode("6-3a no token", await TryJoin(client, Options()), 7101, "AUTH_REQUIRED");

            // 6-3c protocolVersion 2
            client.Http.AuthToken = await http.NewJoinToken(g.token);
            var c = await TryJoin(client, Options(protocolVersion: 2));
            client.Http.AuthToken = null;
            ExpectCode("6-3c protocolVersion 2", c, 7105, "UPDATE_REQUIRED");

            // 6-3f displayName not a string
            client.Http.AuthToken = await http.NewJoinToken(g.token);
            var f = await TryJoin(client, Options(displayName: 42));
            client.Http.AuthToken = null;
            ExpectCode("6-3f displayName 42", f, 7109, "INVALID_OPTIONS");

            // 6-3e visibility private (onCreate)
            client.Http.AuthToken = await http.NewJoinToken(g.token);
            var e = await TryJoin(client, Options(visibility: "private"));
            client.Http.AuthToken = null;
            ExpectCode("6-3e visibility private", e, 7109, "INVALID_OPTIONS");

            // 6-3d same guest twice: seated with T1, then T2 → 7106
            string t1 = await http.NewJoinToken(g.token);
            client.Http.AuthToken = t1;
            var seated = await TryJoin(client, Options());
            client.Http.AuthToken = null;
            SpikeLog.Check(seated.room != null, "6-3d precondition: seated with T1 (" + seated.exception + " " + seated.code + ")");
            if (seated.room != null)
            {
                var other = new Client(cfg.serverUrl);
                other.Http.AuthToken = await http.NewJoinToken(g.token);
                var d = await TryJoin(other, Options());
                other.Http.AuthToken = null;
                ExpectCode("6-3d same guest twice", d, 7106, "ALREADY_IN_MATCH");

                // 6-3b: leave while Waiting (frees the reservation), then replay T1 → 7104
                await seated.room.Leave(true);
                await Task.Delay(1500);
                var replayClient = new Client(cfg.serverUrl);
                replayClient.Http.AuthToken = t1;
                var b = await TryJoin(replayClient, Options());
                replayClient.Http.AuthToken = null;
                ExpectCode("6-3b reused join token after leave", b, 7104, "JOIN_TOKEN_CONSUMED");
                if (b.room != null) await b.room.Leave(true);
            }
            t1 = null;

            // S6 case 2: token cleared before the WebSocket URL is built (right after starting JoinOrCreate)
            var early = new Client(cfg.serverUrl);
            early.Http.AuthToken = await http.NewJoinToken(g.token);
            var pending = TryJoin(early, Options());
            early.Http.AuthToken = null;   // the HTTP request already carries the Bearer; the WS URL will not
            var r = await pending;
            SpikeLog.Write("early_clear", "joined", r.room != null, "exception", r.exception, "code", r.code, "body", r.body);
            if (r.room != null) { await Task.Delay(500); await r.room.Leave(true); }

            SpikeLog.Check(!PlayerPrefs.HasKey("AuthToken"), "PlayerPrefs has no 'AuthToken' key (the SDK's Auth flow was never used)");
        }

        // ------------------------------------------------------------------ S6 main path, S3, S7, S8, S9

        /// <summary>How a room session behaves: play to the end, never press Ready, or send an unknown type.</summary>
        public enum Behaviour { Play, NeverReady, SendUnknown, StayWaiting }

        /// <summary>What the room session observed.</summary>
        public sealed class SessionResult
        {
            public int leaveCode = -1, drops, reconnects, errors;
            public bool welcome, finishedNormal, resyncChecked;
            public MatchFinishedMsg finished;
            public readonly HashSet<string> messageTypes = new HashSet<string>();
            public readonly HashSet<string> eventTypes = new HashSet<string>();
            public readonly List<RawFrame> frames = new List<RawFrame>();
        }

        public async Task<SessionResult> RoomSession(Behaviour behaviour, string label)
        {
            var res = new SessionResult();
            GuestCredential g = await Guest();
            var client = new Client(cfg.serverUrl);

            // Join token: memory only, single use; cleared from the SDK right after JoinOrCreate returns.
            string joinToken = await http.NewJoinToken(g.token);
            client.Http.AuthToken = joinToken;
            Room<RondaRoomState> room;
            try
            {
                room = await client.JoinOrCreate<RondaRoomState>("ronda_1v1", Options());
            }
            finally
            {
                client.Http.AuthToken = null;
                joinToken = null;
            }
            SpikeLog.Write("joined", "label", label, "roomId", room.RoomId, "sessionId", room.SessionId);

            room.Reconnection.Enabled = cfg.reconnectionEnabled;   // S7: off for M2.4 (no reconnection exists)

            // Raw frames (S3/S4 fixtures), from the room's single inbound seam.
            var inner = room.Connection.Dispatch;
            room.Connection.Dispatch = ev =>
            {
                if (ev.Type == ConnectionEvent.Kind.Message && PayloadDecoder.TryReadFrame(ev.Data, out RawFrame raw))
                {
                    res.frames.Add(new RawFrame { type = raw.type, bytes = (byte[])raw.bytes.Clone(), payloadOffset = raw.payloadOffset });
                }
                inner(ev);
            };

            var done = new TaskCompletionSource<bool>();
            int seq = 0, ownSeat = -1, playedAtEventSeq = -1, appliedEventSeq = 0;
            (string type, int seq, Dictionary<string, object> payload) inFlight = default;
            bool readySent = false, announcedThisDeal = false;
            // Before the first state sync the generated Schema object holds its DEFAULTS (phase "Waiting",
            // seatCount 0, rosterVersion 0, no seats): never act on it until a real state has arrived.
            bool stateSeen = false;
            bool staleProbeSent = false;   // S4: the first Ready deliberately uses an old rosterVersion → ROSTER_CHANGED + roster
            object lastOptions = null;
            var model = new ClientModel();

            void Transmit() => _ = room.Send(inFlight.type, inFlight.payload);

            async void Send(string type, Dictionary<string, object> payload)
            {
                if (inFlight.type != null) return;
                seq++;
                payload["seq"] = seq;
                inFlight = (type, seq, payload);
                await Task.Delay(cfg.paceMs);
                SpikeLog.Write("send", "type", type, "seq", seq);
                Transmit();
            }

            void Act()
            {
                if (inFlight.type != null || res.finished != null || behaviour != Behaviour.Play) return;
                int[] legal = null, ranks = null; int optSeq = -1;
                if (lastOptions is TurnOptionsMsg t) { legal = t.legalCardIds; ranks = t.announceableRanks; optSeq = t.eventSeq; }
                else if (lastOptions is MatchSnapshotMsg s) { legal = s.legalCardIds; ranks = s.announceableRanks; optSeq = s.eventSeq; }
                if (legal == null) return;
                if (!announcedThisDeal && ranks.Length > 0)
                {
                    announcedThisDeal = true;
                    Send("announce", new Dictionary<string, object> { { "rank", ranks[0] } });
                    return;
                }
                if (legal.Length > 0)
                {
                    playedAtEventSeq = optSeq;
                    lastOptions = null;
                    Send("play_card", new Dictionary<string, object> { { "cardId", legal[0] } });
                }
            }

            void TryReady()
            {
                var st = room.State;
                if (behaviour != Behaviour.Play || readySent || !stateSeen || st == null || st.phase != "Waiting"
                    || st.seatCount == 0 || st.rosterVersion < 1 || st.seats.Count < st.seatCount) return;
                readySent = true;
                int version = (int)st.rosterVersion;
                if (!staleProbeSent && version > 1) { staleProbeSent = true; version -= 1; SpikeLog.Write("stale_ready_probe", "sentVersion", version, "currentVersion", (int)st.rosterVersion); }
                Send("set_ready", new Dictionary<string, object> { { "ready", true }, { "rosterVersion", version } });
            }

            room.OnStateChange += (state, first) =>
            {
                SpikeLog.Callback("OnStateChange");
                stateSeen = true;
                // Every join/leave before the start resets everyone to Not Ready (contract §7): the simulated player presses Ready again.
                var me = state.seats.FirstOrDefault(x => x.seat == ownSeat);
                if (state.phase == "Waiting" && readySent && inFlight.type == null && me != null && !me.ready) readySent = false;
                SpikeLog.Write("state", "phase", state.phase, "rosterVersion", (long)state.rosterVersion, "seatCount", (int)state.seatCount,
                    "rulesetVersion", (int)state.rulesetVersion, "visibility", state.visibility,
                    "seats", string.Join(";", state.seats.Select(s => s.seat + ":" + s.displayName + ":c" + s.connected + ":r" + s.ready)));
                TryReady();
            };

            void Handle(string type, Action<object> onDto)
            {
                room.OnMessage<Dictionary<string, object>>(type, payload =>
                {
                    SpikeLog.Callback("OnMessage:" + type);
                    res.messageTypes.Add(type);
                    object dto;
                    try { dto = PayloadDecoder.ToDto(type, payload); }
                    catch (Exception e) { SpikeLog.Check(false, "decode " + type + ": " + e.Message); return; }
                    onDto(dto);
                });
            }

            Handle("welcome", d =>
            {
                var w = (WelcomeMsg)d; res.welcome = true; ownSeat = w.yourSeat; model.seat = w.yourSeat;
                SpikeLog.Write("welcome", "yourSeat", w.yourSeat, "protocolVersion", w.protocolVersion, "rulesetVersion", w.rulesetVersion, "phase", w.phase, "roomId", w.roomId);
                if (behaviour == Behaviour.SendUnknown) { SpikeLog.Write("send_unknown"); _ = room.Send("u2_unknown", new Dictionary<string, object>()); }
            });
            Handle("presence", d => { var p = (PresenceMsg)d; SpikeLog.Write("presence", "seat", p.seat, "status", p.status); });
            Handle("command_result", d =>
            {
                var r = (CommandResultMsg)d;
                SpikeLog.Write("command_result", "seq", r.seq, "ok", r.ok, "code", r.code, "expectedSeq", r.expectedSeq?.ToString(),
                    "sealed", r.@sealed == null ? null : r.@sealed.rank + "/" + r.@sealed.kind, "roster", r.roster?.rosterVersion.ToString());
                if (r.code == "RATE_LIMITED" && inFlight.seq == r.seq) { _ = RetryLater(); return; }
                if (inFlight.seq == r.seq) inFlight = default;
                if (r.code == "SEQ_GAP" || r.code == "SEQ_CONFLICT" || r.code == "COMMAND_LIMIT") SpikeLog.Check(false, "no " + r.code);
                if (r.code == "ROSTER_CHANGED") { readySent = false; TryReady(); }   // spike: re-press Ready (a UI would wait for the player)
                Act();
            });
            async Task RetryLater() { await Task.Delay(600); Transmit(); }
            Handle("match_snapshot", d =>
            {
                var s = (MatchSnapshotMsg)d;
                SpikeLog.Write("match_snapshot", "eventSeq", s.eventSeq, "yourSeat", s.yourSeat, "phase", s.phase, "legal", s.legalCardIds.Length,
                    "previews", s.capturePreviews.Count, "hasResult", s.result != null);
                if (s.result != null)
                {
                    // resync during the linger: the snapshot must equal this client's model
                    res.resyncChecked = true;
                    SpikeLog.Check(s.eventSeq == res.finished?.finalEventSeq, "resync snapshot eventSeq == finalEventSeq");
                    SpikeLog.Check(model.Matches(s, out string why), "resync snapshot equals the client model (" + why + ")");
                    SpikeLog.Check(s.result.scores.SequenceEqual(res.finished.scores) && s.result.winnerSeat == res.finished.winnerSeat, "snapshot.result equals match_finished");
                    return;
                }
                model.Load(s);
                appliedEventSeq = s.eventSeq;
                lastOptions = s;
                Act();
            });
            Handle("match_events", d =>
            {
                var m = (MatchEventsMsg)d;
                for (int i = 0; i < m.events.Count; i++)
                {
                    int eventSeq = m.fromSeq + i;
                    var e = m.events[i];
                    res.eventTypes.Add(e.type);
                    if (e is UnknownEventDto u) SpikeLog.Write("unknown_event_skipped", "type", u.type);
                    if (e is DealStartedDto) announcedThisDeal = false;
                    if (eventSeq <= appliedEventSeq) continue;   // covered by the snapshot (contract §6.2)
                    model.Apply(e);
                    appliedEventSeq = eventSeq;
                }
                SpikeLog.Write("match_events", "fromSeq", m.fromSeq, "toSeq", m.toSeq, "types", string.Join(",", m.events.Select(x => x.type)));
            });
            Handle("turn_options", d =>
            {
                var t = (TurnOptionsMsg)d;
                if (t.eventSeq > playedAtEventSeq) lastOptions = t;
                Act();
            });
            Handle("match_finished", d =>
            {
                var f = (MatchFinishedMsg)d; res.finished = f;
                res.finishedNormal = f.reason == "normal";
                SpikeLog.Write("match_finished", "reason", f.reason, "winnerSeat", f.winnerSeat, "scores", string.Join("/", f.scores), "finalEventSeq", f.finalEventSeq);
                if (f.reason == "normal")
                {
                    SpikeLog.Check(model.scores.SequenceEqual(f.scores), "client model scores == match_finished scores (" + string.Join("/", model.scores) + ")");
                    SpikeLog.Check(appliedEventSeq == f.finalEventSeq, "last applied eventSeq == finalEventSeq");
                    _ = ResyncInLinger();
                }
            });
            async Task ResyncInLinger() { await Task.Delay(2500); SpikeLog.Write("send_resync"); _ = room.Send("resync", new Dictionary<string, object> { { "lastEventSeq", appliedEventSeq } }); }
            Handle("matchmaking_timeout", d => SpikeLog.Write("matchmaking_timeout"));
            Handle("ready_timeout", d => SpikeLog.Write("ready_timeout"));

            room.OnDrop += code => { SpikeLog.Callback("OnDrop"); res.drops++; SpikeLog.Write("on_drop", "code", code); };
            room.OnReconnect += () => { SpikeLog.Callback("OnReconnect"); res.reconnects++; SpikeLog.Write("on_reconnect"); };
            room.OnError += (code, message) => { SpikeLog.Callback("OnError"); res.errors++; SpikeLog.Write("on_error", "code", code, "message", message); };
            room.OnLeave += code =>
            {
                SpikeLog.Callback("OnLeave");
                SpikeLog.Write("on_leave", "code", code, "retryCount", room.Reconnection.RetryCount, "isReconnecting", room.Reconnection.IsReconnecting);
                if (res.leaveCode != -1) SpikeLog.Check(false, "OnLeave fired more than once");
                res.leaveCode = code;
                done.TrySetResult(true);
            };

            TryReady();   // the first state may already be here

            var finishedFirst = await Task.WhenAny(done.Task, Task.Delay(cfg.waitSeconds * 1000));
            if (finishedFirst != done.Task)
            {
                SpikeLog.Write("timeout_waiting_for_leave", "seconds", cfg.waitSeconds);
                await room.Leave(true);
            }
            await Task.Delay(10000);   // S7: watch 10 s after the close for any reconnection activity
            SpikeLog.Write("after_close", "drops", res.drops, "reconnects", res.reconnects, "retryCount", room.Reconnection.RetryCount, "isReconnecting", room.Reconnection.IsReconnecting);

            SaveFrames(label, res.frames);
            SpikeLog.Write("session_summary", "label", label, "leaveCode", res.leaveCode, "welcome", res.welcome,
                "messageTypes", string.Join(",", res.messageTypes.OrderBy(x => x)), "eventTypes", string.Join(",", res.eventTypes.OrderBy(x => x)),
                "frames", res.frames.Count);
            SpikeLog.Check(res.welcome, "welcome reached the handler registered right after JoinOrCreate returned");
            return res;
        }

        private void SaveFrames(string label, List<RawFrame> frames)
        {
            string dir = Path.Combine(outDir, "frames", label);
            Directory.CreateDirectory(dir);
            for (int i = 0; i < frames.Count; i++)
            {
                File.WriteAllBytes(Path.Combine(dir, i.ToString("D4") + "_" + frames[i].type + ".bin"), frames[i].bytes);
            }
        }

        // ------------------------------------------------------------------ S4 fixtures

        private static readonly Dictionary<string, Type> TypedProbe = new Dictionary<string, Type>
        {
            { "welcome", typeof(WelcomeMsg) }, { "presence", typeof(PresenceMsg) }, { "command_result", typeof(CommandResultMsg) },
            { "match_finished", typeof(MatchFinishedMsg) }, { "turn_options", typeof(TypedTurnOptionsProbe) },
        };

        /// <summary>
        /// Decodes every fixture frame through the generic path, the DTO mapping and (where meaningful) the
        /// SDK's typed path, and logs a SHA-256 per fixture and in total. Run unchanged in the Editor and on the device.
        /// </summary>
        public static string FixtureDigests(IEnumerable<(string name, byte[] bytes)> fixtures)
        {
            var lines = new List<string>();
            foreach (var (name, bytes) in fixtures.OrderBy(f => f.name, StringComparer.Ordinal))
            {
                string line;
                if (!PayloadDecoder.TryReadFrame(bytes, out RawFrame raw)) line = name + " NOT_A_ROOM_DATA_FRAME";
                else
                {
                    string generic, dto, typed;
                    try { var g = PayloadDecoder.DecodeGeneric(raw); generic = PayloadDecoder.Sha256(PayloadDecoder.Canonical(g)); dto = PayloadDecoder.Sha256(PayloadDecoder.Canonical(PayloadDecoder.ToDto(raw.type, g))); }
                    catch (Exception e) { generic = "ERR"; dto = "ERR:" + e.GetType().Name + ":" + e.Message; }
                    if (TypedProbe.TryGetValue(raw.type, out Type t))
                    {
                        try { typed = PayloadDecoder.Sha256(PayloadDecoder.Canonical(PayloadDecoder.DecodeTyped(raw, t))); }
                        catch (Exception e) { typed = "ERR:" + e.GetType().Name + ":" + e.Message; }
                    }
                    else typed = "n/a";
                    line = name + " type=" + raw.type + " generic=" + generic + " dto=" + dto + " typed=" + typed;
                }
                lines.Add(line);
                SpikeLog.Write("fixture", "line", line);
            }
            string total = PayloadDecoder.Sha256(string.Join("\n", lines));
            SpikeLog.Write("fixture_total", "count", lines.Count, "sha256", total);
            return total;
        }
    }

    /// <summary>
    /// What the spike client knows, built only from the snapshot and events (no rules): the table,
    /// its own hand, scores and pile counts. Compared with the server's final result and resync snapshot.
    /// </summary>
    public sealed class ClientModel
    {
        public int seat = -1;
        public readonly List<int> table = new List<int>();
        public readonly List<int> hand = new List<int>();
        public int[] scores = { 0, 0 };
        public int[] pileCounts = { 0, 0 };

        public void Load(MatchSnapshotMsg s)
        {
            seat = s.yourSeat;
            table.Clear(); table.AddRange(s.table);
            hand.Clear(); hand.AddRange(s.yourHand);
            scores = (int[])s.scores.Clone();
            pileCounts = (int[])s.pileCounts.Clone();
        }

        public void Apply(GameEventDto e)
        {
            switch (e)
            {
                case DeckStartedDto _: table.Clear(); pileCounts = new[] { 0, 0 }; break;
                case DealStartedDto d: hand.Clear(); hand.AddRange(d.yourHand); break;
                case CardPlayedDto p:
                    if (p.seat == seat) hand.Remove(p.card);
                    if (p.isCapture) { foreach (int c in p.captured) table.Remove(c); pileCounts[p.seat] += 1 + p.captured.Length; }
                    else table.Add(p.card);
                    break;
                case ScoreAwardedDto s: scores[s.seat] = s.newScore; break;
                case DeckTalliedDto t: table.Clear(); pileCounts = (int[])t.pileCounts.Clone(); break;
                case MatchEndedDto m: scores = (int[])m.scores.Clone(); break;
            }
        }

        public bool Matches(MatchSnapshotMsg s, out string why)
        {
            if (!scores.SequenceEqual(s.scores)) { why = "scores " + string.Join("/", scores) + " vs " + string.Join("/", s.scores); return false; }
            if (!table.OrderBy(x => x).SequenceEqual(s.table.OrderBy(x => x))) { why = "table"; return false; }
            if (!hand.OrderBy(x => x).SequenceEqual(s.yourHand.OrderBy(x => x))) { why = "hand"; return false; }
            if (!pileCounts.SequenceEqual(s.pileCounts)) { why = "pileCounts " + string.Join("/", pileCounts) + " vs " + string.Join("/", s.pileCounts); return false; }
            why = "scores, table, hand, piles equal";
            return true;
        }
    }
}
