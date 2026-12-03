// U-2 spike bot: an independent second client for the Zellige server (contract 1.1.0).
// It plays ONLY cards the server lists as legal (`legalCardIds`) and announces only ranks the
// server lists (`announceableRanks`). It contains no Ronda rules.
//
// Usage: node bot.mjs [--url http://localhost:2567] [--mode play|leave-after|churn] [--plays N]
//                     [--matches N] [--name Bot] [--profile a] [--log file.jsonl]
//   play         Ready, play the whole match, stay through the 30 s linger until the server closes (4000).
//   leave-after  Ready, play N of its own cards, then leave (consented) during play → server abort.
//   churn        Join, leave after 3 s while Waiting, rejoin (new join token): provokes ROSTER_CHANGED.
import { Client } from "@colyseus/sdk";
import { readFileSync, writeFileSync, mkdirSync, appendFileSync, existsSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const args = Object.fromEntries(process.argv.slice(2).reduce((acc, a, i, all) => {
  if (a.startsWith("--")) acc.push([a.slice(2), all[i + 1] && !all[i + 1].startsWith("--") ? all[i + 1] : "true"]);
  return acc;
}, []));
const BASE = args.url ?? "http://localhost:2567";
const MODE = args.mode ?? "play";
const PLAYS = Number(args.plays ?? 4);
const MATCHES = Number(args.matches ?? 1);
const NAME = args.name ?? "SpikeBot";
const LOG = args.log ?? null;
const PROFILE = (args.profile ?? "default").replace(/[^A-Za-z0-9_-]/g, "");
const STATE_FILE = join(here, ".state", `guest-${PROFILE}.json`);   // one cached guest per bot profile

const redact = (t) => (typeof t === "string" ? "…" + t.slice(-4) : t);
function log(kind, data = {}) {
  const line = JSON.stringify({ t: new Date().toISOString(), kind, ...data });
  console.log(line);
  if (LOG) appendFileSync(LOG, line + "\n");
}

async function api(path, bearer, body) {
  const res = await fetch(BASE + "/api/v1/" + path, {
    method: "POST",
    headers: { "Content-Type": "application/json", ...(bearer ? { Authorization: "Bearer " + bearer } : {}) },
    body: JSON.stringify(body),
  });
  const json = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(`${path} ${res.status} ${json.error}`);
  return json;
}

// The guest is cached (the server allows 5 new guests per hour per IP); refreshed within 7 days of expiry.
async function guestToken() {
  let g = existsSync(STATE_FILE) ? JSON.parse(readFileSync(STATE_FILE, "utf8")) : null;
  const now = Math.floor(Date.now() / 1000);
  if (g && g.expiresAt - now < 7 * 86400) {
    try { g = await api("guest/refresh", g.token, {}); log("guest_refreshed", { guestId: g.guestId }); }
    catch (e) { log("guest_refresh_failed", { error: String(e) }); g = null; }
  }
  if (!g) {
    g = await api("guest", null, { clientVersion: "u2-spike-bot", platform: "editor" });
    log("guest_created", { guestId: g.guestId });
  }
  mkdirSync(dirname(STATE_FILE), { recursive: true });
  writeFileSync(STATE_FILE, JSON.stringify(g));
  return g.token;
}

async function joinRoom(client, token) {
  const { joinToken } = await api("session", token, {});
  client.auth.token = joinToken;                      // memory only, single use
  try {
    return await client.joinOrCreate("ronda_1v1", { protocolVersion: 1, displayName: NAME, visibility: "public" });
  } finally {
    client.auth.token = undefined;                     // discarded after any outcome
  }
}

function playMatch(room) {
  return new Promise((resolve) => {
    let seq = 0;
    let inFlight = null;          // the one unacknowledged command
    let readySent = false;
    let ownPlays = 0;
    let announcedThisDeal = false;
    let lastOptions = null;
    let playedAtEventSeq = -1;   // options at or before this eventSeq are spent (contract §6.3)
    const out = { seat: null, finished: null, events: 0, closeCode: null };

    // One command in flight. A RATE_LIMITED command is re-sent unchanged with the SAME seq
    // (contract §6.1: not cached, seq not consumed). Commands are paced like a human player.
    const PACE_MS = Number(args.pace ?? 350);
    const transmit = () => { room.send(inFlight.type, { seq: inFlight.seq, ...inFlight.payload }); log("send", { type: inFlight.type, seq: inFlight.seq, ...inFlight.payload }); };
    const send = (type, payload) => {
      if (inFlight) return false;
      seq += 1;
      inFlight = { type, seq, payload };
      setTimeout(transmit, PACE_MS);
      return true;
    };

    const act = () => {
      if (inFlight || !lastOptions || out.finished) return;
      if (!announcedThisDeal && lastOptions.announceableRanks?.length) {
        announcedThisDeal = true;
        send("announce", { rank: lastOptions.announceableRanks[0] });
        return;
      }
      if (lastOptions.legalCardIds?.length) {
        if (MODE === "leave-after" && ownPlays >= PLAYS) {
          log("leaving_during_play", { ownPlays });
          room.leave(true);
          return;
        }
        const cardId = lastOptions.legalCardIds[0];
        playedAtEventSeq = lastOptions.eventSeq;
        lastOptions = null;
        ownPlays += 1;
        send("play_card", { cardId });
      }
    };

    const tryReady = () => {
      const st = room.state;
      if (readySent || !st || st.phase !== "Waiting" || st.seats.length < st.seatCount) return;
      readySent = send("set_ready", { ready: true, rosterVersion: st.rosterVersion });
    };

    room.onStateChange((st) => {
      // Every join/leave before the start resets everyone to Not Ready (contract §7): press Ready again.
      const me = st.seats.find((x) => x.seat === out.seat);
      if (st.phase === "Waiting" && readySent && !inFlight && me && !me.ready) readySent = false;
      log("state", { phase: st.phase, rosterVersion: st.rosterVersion, seats: st.seats.map((s) => ({ seat: s.seat, n: s.displayName, c: s.connected, r: s.ready })) });
      tryReady();
    });
    room.onMessage("welcome", (m) => { out.seat = m.yourSeat; log("welcome", m); });
    room.onMessage("presence", (m) => log("presence", m));
    room.onMessage("command_result", (m) => {
      log("command_result", m);
      if (m.code === "RATE_LIMITED" && inFlight && m.seq === inFlight.seq) { setTimeout(transmit, 600); return; }
      if (inFlight && m.seq === inFlight.seq) inFlight = null;
      if (m.code === "ROSTER_CHANGED") { readySent = false; tryReady(); }
      act();
    });
    room.onMessage("match_snapshot", (m) => {
      log("match_snapshot", { eventSeq: m.eventSeq, yourSeat: m.yourSeat, legal: m.legalCardIds, ranks: m.announceableRanks });
      lastOptions = m;
      act();
    });
    room.onMessage("match_events", (m) => {
      out.events = m.toSeq;
      if (m.events.some((e) => e.type === "dealStarted")) announcedThisDeal = false;
      log("match_events", { fromSeq: m.fromSeq, toSeq: m.toSeq, types: m.events.map((e) => e.type) });
    });
    room.onMessage("turn_options", (m) => { if (m.eventSeq > playedAtEventSeq) lastOptions = m; log("turn_options", { eventSeq: m.eventSeq, legal: m.legalCardIds, ranks: m.announceableRanks }); act(); });
    room.onMessage("match_finished", (m) => { out.finished = m; log("match_finished", m); });
    room.onMessage("matchmaking_timeout", (m) => log("matchmaking_timeout", m));
    room.onMessage("ready_timeout", (m) => log("ready_timeout", m));
    room.onLeave((code) => { out.closeCode = code; log("leave", { code }); resolve(out); });
    room.onError((code, message) => log("room_error", { code, message }));
    tryReady();
  });
}

async function main() {
  log("start", { base: BASE, mode: MODE, plays: PLAYS, matches: MATCHES });
  const token = await guestToken();
  for (let i = 0; i < MATCHES; i++) {
    const client = new Client(BASE);
    if (MODE === "churn") {
      const first = await joinRoom(client, token);
      log("joined", { roomId: first.roomId });
      await new Promise((r) => setTimeout(r, 3000));
      await first.leave(true);
      log("left_waiting_room");
      await new Promise((r) => setTimeout(r, 1500));
    }
    const room = await joinRoom(client, token);
    log("joined", { roomId: room.roomId, sessionId: room.sessionId });
    const result = await playMatch(room);
    log("match_done", { index: i + 1, ...result });
  }
  log("done");
}

main().catch((e) => { log("fatal", { error: String(e?.stack ?? e), code: e?.code }); process.exitCode = 1; });
