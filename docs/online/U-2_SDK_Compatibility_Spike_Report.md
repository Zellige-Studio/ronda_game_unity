# U-2 — Colyseus C# SDK Compatibility Spike: Report

**Date:** 2026-12-02 · **Plan:** `U-2_SDK_Compatibility_Spike_Plan.md` **r2** · **Server:** `Zellige-server` `bbf587e` (M2.4, contract 1.1.0, `PROTOCOL_VERSION` 1), run locally on Windows · **Unity:** 2022.3.62f3 · **SDK:** `io.colyseus.sdk` 0.18.11 @ `b7e379db6b57d91295047306f49c5d51fbb8a272`

## Verdict

**CONDITIONAL ACCEPT** of `io.colyseus.sdk` 0.18.11 @ `b7e379db6b57d91295047306f49c5d51fbb8a272`.

- **Verified in the Editor:** every item that can be tested without the phone passed against the real server.
- **Built and inspected:** the four ARM64 IL2CPP APKs built cleanly.
- **Pending — no Android device was attached** (`adb devices` empty all session), so the following are **not run on a device yet**:
  - device runtime of S4 (Editor/device digest identity);
  - S8 on device;
  - S10 runtime (adb reverse and LAN);
  - S11 runtime (Minimal/Medium).

  The APKs and the exact procedure are ready (§5).
- **Final acceptance waits for those device runs and for the licence decision in §4.**
- No device behaviour is claimed in this report.

---

## 1. Results per item

**Status values:** PASS (Editor) · PASS (build) · PENDING (device) · FINDING.

| # | Item | Result | Evidence |
|--:|---|---|---|
| 1 | Pinned SDK install, package integrity | **PASS** | `packages-lock.json`: `"hash": "b7e379db6b57d91295047306f49c5d51fbb8a272"`, version 0.18.11, source git; assemblies `ColyseusSDK`, `colyseus.nativewebsocket`, `Colyseus.Editor`; 0 compile errors; existing suites unchanged (§3). **Finding F1:** UPM refuses the 12-character SHA ("Could not clone … Make sure [b7e379db6b57] is a valid … full commit hash"); the manifest must carry the **full 40-character SHA**. |
| 2 | Schema generation, roster decoding | **PASS** | The server's own `schema-codegen` (@colyseus/schema 5.0.51) generated `RondaRoomState`/`SeatState` from the Schema 5 builder syntax, with `[Preserve]` constructors and correct defaults. The roster decoded live: `phase`, `visibility`, `seatCount 2`, `rosterVersion` 1→7, `rulesetVersion 1`, `seats[seat,displayName,connected,ready]`; Waiting→InProgress→Finished observed; no `SCHEMA_MISMATCH`. **Finding F2** (U-1 rule): before the first sync the generated object holds its **defaults** (`phase "Waiting"`, `seatCount 0`, `rosterVersion 0`); acting on it sent `rosterVersion 0` and the server closed with 4002. A client must not act on room state before the first `OnStateChange`. |
| 3 | Typed messages, mixed events | **PASS** | All 9 live server message types decoded (`welcome`, `presence`, `command_result`, `match_snapshot`, `match_events`, `turn_options`, `match_finished`, `matchmaking_timeout`, `ready_timeout`); all 8 projected event types typed; unknown event types are skipped (test). Live path: `OnMessage<Dictionary<string,object>>` → `PayloadDecoder` → DTOs. The SDK's own typed path (`MsgPack.Deserialize` into a class) gave identical digests for `welcome`, `presence`, `command_result`, `match_finished` (§2). |
| 4 | Optional keys, signed ints, `capturePreviews`, identical Editor/device decoding | **Editor PASS; device PENDING** | 22 real server frames are fixtures (`Assets/ZelligeSpike/Fixtures`, `docs/online/u2_captures`). EditMode tests (9/9) cover: absent `code`/`expectedSeq`/`sealed`/`roster`/`result`; present `sealed`, `ROSTER_CHANGED`+`roster`, snapshot `result`; `-1` (`deckTallied`, abandoned `winnerSeat`); every msgpack integer width; `capturePreviews` keys = legal card ids. **Editor reference total SHA-256 `d80a955d1fd91eebf65b5328847fde190146eca17c29fe57267ec5c48ec2110b`** (per-fixture lines in §2). The device must print the same lines and total. |
| 5 | Guest, refresh, session token | **PASS** (Editor) | `POST /guest` → guest; `/guest/refresh` → same `guestId`; `/session` → join token, `expiresInSeconds 600`; negatives: refresh without body → 400 `INVALID_REQUEST`, extra key → 400 `INVALID_REQUEST`, bad bearer → 401 `AUTH_INVALID`; tokens appear in logs only as `…XXXX`. |
| 6 | Matchmaking auth over HTTP and WebSocket; token lifetime | **PASS** (Editor) | **Main path:** `Http.AuthToken = joinToken` → `await JoinOrCreate` → `Http.AuthToken = null` → full matches complete. **Error codes,** each exactly as verified against the server (r2 table), read from the SDK's `HttpException.StatusCode`, which the SDK takes from the body `{code, error}`: 7101 `AUTH_REQUIRED`, 7105 `UPDATE_REQUIRED`, 7109 `INVALID_OPTIONS` (displayName 42), 7109 (visibility private), 7106 `ALREADY_IN_MATCH`, 7104 `JOIN_TOKEN_CONSUMED` (after a consented leave). `PlayerPrefs` has no `AuthToken` key. **Finding F3 (early clear):** clearing `Http.AuthToken` right after *starting* `JoinOrCreate` still joins: the server authenticates the HTTP matchmaking request (Bearer); the WebSocket's `_authToken` is not required. Recommendation for U-1: clear it after the await anyway (simplest, verified). |
| 7 | Close codes, auto-reconnection disabled | **PASS** (Editor) | Explicit tests with `room.Reconnection.Enabled = false` (§2.3): **4000** (Ready timeout; linger end; abort), **4001** (graceful server shutdown), **4002** (unknown message type), **1006** (server force-killed mid-match). Each: exactly one `OnLeave(code)`, `OnReconnect` 0, `RetryCount` 0, nothing in the 10 s after the close. **Control** (reconnection enabled, SDK default): 15 failed retries over ~2 min (16 `OnDrop`, `Unable to connect`), then `OnLeave(4003)`. **Finding F4:** the SDK's own consented `Leave()` also reports **4000** (`CloseCode.CONSENTED`), the same number as the server's removal code; the client must track that it called `Leave()`. |
| 8 | Main-thread callbacks | **Editor PASS; device PENDING** | Every SDK callback (OnMessage ×9 types, OnStateChange, OnDrop, OnReconnect, OnError, OnLeave) compared its thread with the main thread: e.g. 464/0, 546/0, 428/0 on/off main thread in the three full matches. The device build runs the same check. |
| 9 | ARM64 Android IL2CPP build | **PASS (build); runtime PENDING** | `Builds/U2Spike_dev_minimal.apk` (IL2CPP, ARM64, Development) built with 0 errors; `libil2cpp.so` 38.1 MB. **INTERNET permission present without forcing it** (Unity adds it). `android:debuggable` set in the development APK only. Package `com.pyramidStudio.Zellige`, label unchanged. **Finding F5:** neither APK manifest has `usesCleartextTraffic` or a network-security config, so whether `http://`/`ws://` to the dev server works on the phone is a **device-only** question (§6 R-A). |
| 10 | Minimal and Medium stripping | **PASS (build); runtime PENDING** | Development APKs: Minimal (`libil2cpp.so` 38,085,592 B), Medium (31,666,744 B), **Medium without `link.xml`** (30,564,680 B: the difference is what `link.xml` keeps). Stripping restored to Minimal after every build. |
| 11 | Full scripted match vs an independent client | **PASS** (Editor) | Three complete matches against the Node bot (`@colyseus/sdk` 0.18.10), Unity at **seat 1** (41/23, 44/29) and **seat 0** (44/28, with roster churn). In each: `reason normal`, identical scores and winner on both clients, `last applied eventSeq == finalEventSeq`, a resync snapshot in the linger equal to the client model (scores, table, own hand, piles), then one `OnLeave(4000)`. Unity received no rejected command. Neither client contains Ronda rules (plays only `legalCardIds[0]`, announces only `announceableRanks[0]`). |
| 12 | Licence and dependency review | **FINDING (owner decision)** | See §4. |

---

## 2. Evidence details

### 2.1 Editor fixture digests (reference for the device)

Per fixture: generic dictionary digest, DTO digest, SDK typed-path digest (first 12 hex characters here; the full 64-character lines and the total are in `docs/online/u2_captures/editor_fixture_digests.jsonl`, the file a device run is compared with).

| Fixture | Type | generic | dto | typed |
|---|---|---|---|---|
| 01_welcome | welcome | ffea75486f8b | 1518e119795f | 1518e119795f |
| 02_presence_connected | presence | 4c2c2eb6ce42 | d7ea61e10bb2 | d7ea61e10bb2 |
| 03_presence_left | presence | 6b809a1bd086 | 4d798d14d034 | 4d798d14d034 |
| 04_command_result_ok | command_result | ef1eeac8985d | 76b54b15dc89 | 76b54b15dc89 |
| 05_command_result_sealed | command_result | 8648b5b66ab3 | 2f4482e42af7 | 2f4482e42af7 |
| 06_command_result_roster_changed | command_result | 09ddb5191ae7 | f6e5ce966cb6 | f6e5ce966cb6 |
| 07_match_snapshot_start | match_snapshot | 414ff3c8c52a | 9294ed4bd16a | n/a |
| 08_match_snapshot_resync_result | match_snapshot | 43c9350925ea | 311c7a162b66 | n/a |
| 09_match_events_start | match_events | e90b88c326f6 | 8f019544f36f | n/a |
| 10_match_events_capture | match_events | 7ef15be44842 | 89fe574869bb | n/a |
| 11_match_events_drop | match_events | c99e0ba25b50 | 42a59a3e5689 | n/a |
| 12_match_events_announcements | match_events | 2d0ed275d208 | a47a10223b11 | n/a |
| 14_match_events_score | match_events | 7ef15be44842 | 89fe574869bb | n/a |
| 16_match_events_deck_tallied_minus1 | match_events | 6e28959e5923 | 4c372a87662c | n/a |
| 17_match_events_match_ended | match_events | 8da9e9a4afb7 | 8bea1ca8d552 | n/a |
| 18_turn_options_with_previews | turn_options | 633aae14f893 | 485104209ac4 | e048265b6c0d |
| 19_turn_options_not_your_turn | turn_options | 4a3080b9f0c1 | 1bc064211b3b | d15a5ddbed4e |
| 20_turn_options_announceable | turn_options | f41990c64a6a | 7a96563378f9 | 1ff2110554f2 |
| 21_match_finished_normal | match_finished | d89d25d70e26 | 7ade606b383e | 7ade606b383e |
| 22_match_finished_abandoned_minus1 | match_finished | d8fa1209dda4 | 02e928b05ae1 | 02e928b05ae1 |
| 23_matchmaking_timeout | matchmaking_timeout | 44136fa355b3 | 44136fa355b3 | n/a |
| 24_ready_timeout | ready_timeout | 44136fa355b3 | 44136fa355b3 | n/a |

**Total: `d80a955d1fd91eebf65b5328847fde190146eca17c29fe57267ec5c48ec2110b`** (22 fixtures).

- **Typed vs DTO for `turn_options`:** the typed digest differs from the DTO digest only by design. The typed probe keeps `capturePreviews` keys as strings; the DTO converts them to ints.
- **Gaps:**
  - No announcement-tie frame (`announcementsResolved.winner = -1`) occurred in these matches. `-1` is covered by `deckTallied` and the abandoned `match_finished`.
  - Fixtures 10 and 14 are the same frame; it contains both a capture and a score.

### 2.2 Full matches (Editor ↔ bot)

| Run | Unity seat | Result (both clients) | finalEventSeq | Callbacks on/off main | Close |
|---|--:|---|--:|---|---|
| m1 | 1 | normal, winner 0, 41/23 | 425 | 464 / 0 | 4000 (linger end) |
| m3 | 0 | normal, winner 0, 44/28 (bot left and rejoined first: `presence` connected/left/connected; stale-version probe → `ROSTER_CHANGED` + `roster`) | 493 | 546 / 0 | 4000 |
| m4 | 1 | normal, winner 0, 44/29 | 400 | 428 / 0 | 4000 |
| abort | 1 | `abandoned`, winnerSeat −1, 1/2 (bot left during play) | 34 | — | 4000 |

### 2.3 Close-code tests (`Reconnection.Enabled = false`)

| Test | Provoked by | Observed |
|---|---|---|
| S7-4000 (a) | Unity never Ready, bot Ready, 60 s | `ready_timeout {}` → `OnLeave(4000)`; drops 0, reconnects 0, RetryCount 0 |
| S7-4000 (b) | 30 s linger after a normal match | `OnLeave(4000)` (×3 matches); 0 / 0 / 0 |
| S7-4000 (abort) | bot leaves during play | `match_finished {abandoned, -1}` → `OnLeave(4000)`; 0 / 0 / 0 |
| S7-4000 (TTL) | Unity alone in a public room for 120 s | `matchmaking_timeout {}` → `OnLeave(4000)`; 0 / 0 / 0 |
| S7-4001 | graceful server shutdown while waiting | `OnLeave(4001)`; 0 / 0 / 0 |
| S7-4002 | `room.Send("u2_unknown", {})` | `OnLeave(4002)`; 0 / 0 / 0 (also seen for a malformed `set_ready`, F2) |
| S7-1006 | server process force-killed mid-match | `OnDrop(1006)` then immediately `OnLeave(1006)`; reconnects 0, RetryCount 0, `IsReconnecting` false |
| S7-1006 control | same, reconnection **enabled** | 16 `OnDrop`, 15 `OnError("Unable to connect to the remote server")` over ~2 min, then `OnLeave(4003)`, RetryCount 15 |

**How the server stop was done (Windows).** On Windows, a console Ctrl+C did not reach the dev server: processes started from the tool environment inherit "ignore Ctrl+C". So the dev server was started with Node's inspector bound to `127.0.0.1:9230`, and `process.emit('SIGINT')` was evaluated through it. This runs exactly the server's own SIGINT listeners (Colyseus graceful shutdown); no server code or configuration was changed.

### 2.4 Regression

| Suite | Before U-2 | After the SDK install | After the spike |
|---|---|---|---|
| EditMode | 279 / 279 | 279 / 279 | **288 / 288** (279 existing + 9 `Zellige.Spike.Tests`) |
| PlayMode | 10 / 10 | 10 / 10 | **10 / 10** |
| Golden master | 2 / 2, `7ff012fe113351e9`, `390f3d5d08a2cfb2` | — | **2 / 2, unchanged** |
| Console | 0 errors / 0 warnings | 1 harmless package warning (an empty `Runtime/Example/Schema` folder without a `.meta` file, ignored by Unity) | 0 errors |

The MCP PlayMode runner turned on `m_EnterPlayModeOptionsEnabled` after each PlayMode run (three times). It was restored each time through the Editor API, per the r2 rule; `EditorSettings.asset` equals HEAD.

---

## 3. Files changed

| File | Change |
|---|---|
| `ronda_game/Packages/manifest.json` | +1 line: `"io.colyseus.sdk": "https://github.com/colyseus/colyseus-unity-sdk.git#b7e379db6b57d91295047306f49c5d51fbb8a272"` |
| `ronda_game/Packages/packages-lock.json` | +7 lines (Unity-generated SDK entry, `hash` = the full SHA) |
| `ronda_game/ProjectSettings/ProjectSettings.asset` | `insecureHttpOption: 0 → 1` (DevelopmentOnly, approved) **and** `managedStrippingLevel: Android: 4` (**deviation, see below**) |
| `.gitignore` | +3 lines: `tools/u2-spike-bot/node_modules/`, `tools/u2-spike-bot/.state/` |
| `ronda_game/Assets/ZelligeSpike/**` (new, with `.meta` files) | `Zellige.Spike.asmdef` (references only `ColyseusSDK`; not referenced by any `Zellige.*` assembly); `Generated/` (2 classes + `GENERATED_FROM.md`); `Dto/Messages.cs`; `Decode/PayloadDecoder.cs`; `SpikeHttp.cs`; `SpikeLog.cs`; `SpikeScenarios.cs`; `SpikeRunner.cs`; `Scenes/U2Spike.unity` (not in Build Settings); `link.xml`; `Editor/` (`Zellige.Spike.Editor.asmdef`, `SpikeBuild.cs`); `Tests/` (`Zellige.Spike.Tests.asmdef`, `FixtureDecodeTests.cs`); `Fixtures/` (22 `.bytes`) |
| `tools/u2-spike-bot/` (new) | `package.json`, `package-lock.json` (`@colyseus/sdk` 0.18.10 exact), `bot.mjs` (`node_modules/` and `.state/` ignored) |
| `docs/online/` (new) | `U-2_SDK_Compatibility_Spike_Plan.md` (r2), this report, `u2_captures/` (22 `.msgpack` + 22 `.json`; no tokens or guest ids) |
| `Builds/U2Spike_*.apk` | 4 APKs (ignored by git) |

**Unchanged:**
- `Assets/Zellige/**` (gameplay, scenes, tests);
- `EditorBuildSettings.asset`;
- `EditorSettings.asset`;
- package ID and display name;
- the app-icon files;
- the server repository (clean at `bbf587e`).

**Not changed by the spike:** `ronda_game/.plastic/plastic.changes` and `plastic.wktree` show changes. They are Unity Version Control plugin caches and should be left unstaged as before.

**Deviation (one extra settings line).** Restoring the stripping level after a spike build makes Unity write an **explicit** `managedStrippingLevel → Android: 4` (Minimal). HEAD has no Android entry, which means the same Minimal default, so behaviour is identical. The Unity API cannot remove the entry. Options: keep it (harmless, explicit), or revert that one line by hand with the Editor closed. **Owner decision D-U2-4.**

**Environment (outside both repositories):**
- the dev guest-token secret `%USERPROFILE%\zellige-dev-guest-secret` (per the server README);
- the spike's cached guest at `persistentDataPath/u2spike/guest.json`;
- bot guests in `tools/u2-spike-bot/.state/` (ignored).

The guests are cached rather than created per run because the server allows 5 new guests per hour per IP.

---

## 4. Licence and dependency review (item 12)

| Component (inside the SDK package) | Licence | Obligation / concern |
|---|---|---|
| Colyseus Unity SDK (`Runtime/Colyseus`, Editor) | MIT (© Lucid Sight, Endel Dreyer) | Keep the notice |
| NativeWebSocket (`Runtime/WebSocket`) | Apache-2.0 (upstream `endel/NativeWebSocket`); no header in the bundled files | Keep the notice; NOTICE file handling |
| MiscUtil endian converters (`Serializer/Conversion`) | MiscUtil licence (BSD-style, Jon Skeet & Marc Gravell) | **Attribution required** in documentation or in-app acknowledgements |
| **GameDevWare.Serialization** (`Runtime/GameDevWare.Serialization`, msgpack/JSON) | **Unity Asset Store EULA** ("Json & MessagePack Serialization" asset, © Denis Zykov) — **not open source** | Redistribution inside a built app is what the Asset Store EULA covers, but this copy reaches us through the SDK's git repository. **Owner/legal decision D-U2-1** before release: accept, or ask Colyseus about the terms |

No other runtime dependency: the package has empty `dependencies`.

**The bot** (development tool only, never shipped) uses `@colyseus/sdk` 0.18.10 (MIT) with `msgpackr` and `ws` (MIT). npm skipped the optional native `msgpackr-extract` install script; the pure-JS path was used.

---

## 5. Device procedure (to complete S4, S8, S10, S11)

Prerequisites: a dedicated ARM64 test phone with USB debugging; the local server running; `adb` = Unity's bundled `…/AndroidPlayer/SDK/platform-tools/adb.exe`.

1. **Connect:** `adb devices` shows the phone.
2. **Start the server:** `GUEST_TOKEN_KID=dev-1`, `GUEST_TOKEN_SECRET_FILE=%USERPROFILE%\zellige-dev-guest-secret`, `npx tsx src/index.ts` (in `Zellige-server`).
3. **S10a (USB):** `adb reverse tcp:2567 tcp:2567`.
4. **Opponent:** in `tools/u2-spike-bot`, run `node bot.mjs --mode play --profile a`.
5. **Install and start:**
   - `adb install -r Builds/U2Spike_dev_minimal.apk`;
   - `adb shell am start -n com.pyramidStudio.Zellige/com.unity3d.player.UnityPlayerActivity`;
   - with no config file, the APK runs `identity`, `fixtures` and `match` automatically against `http://localhost:2567`.
6. **Watch:** `adb logcat -s Unity | findstr "[U2]"`. Pass when:
   - each `fixture` line and the `fixture_total` equals §2.1 (`d80a955d…`);
   - `run_end` is PASS;
   - the thread summary shows 0 calls off the main thread.
7. **Close codes on the device:** use the APK's buttons (`send_unknown`, `ready_never`, `stay_waiting`). Repeat the 1006 case by turning on airplane mode mid-match.
8. **S11:** repeat steps 5–6 with `U2Spike_dev_medium.apk` and with `U2Spike_dev_medium_nolink.apk` (diagnostic: record whether it fails and where).
9. **Cleartext refusal:** `U2Spike_nondev_minimal.apk` must fail the `identity` scenario with an insecure-connection error.
10. **S10b (LAN):**
    - write a config with `"serverUrl":"http://<PC-LAN-IP>:2567"`: `adb shell run-as com.pyramidStudio.Zellige` (development APK), file `files/u2spike/config.json`;
    - add the firewall rule only if refused: `New-NetFirewallRule -DisplayName "Zellige U2 spike dev server" -Direction Inbound -Protocol TCP -LocalPort 2567 -Profile Private -RemoteAddress LocalSubnet -Action Allow`;
    - remove it afterwards (`Remove-NetFirewallRule -DisplayName "Zellige U2 spike dev server"`).
11. **Afterwards:** `adb uninstall com.pyramidStudio.Zellige` on the test phone.

---

## 6. Risks and findings for U-1

| # | Item | Recommendation |
|---|---|---|
| R-A | **Cleartext on Android is unverified:** no `usesCleartextTraffic` in the dev manifest; Unity's development-only setting may not be enough for Android's own cleartext policy (API 28+) | Device step 9/10. If refused, U-1 adds a **debug-only** network-security config limited to the dev hosts (an owner decision, because it is a manifest change) |
| F1 | Short SHA rejected by UPM | Always pin the full 40-character SHA |
| F2 | Generated Schema defaults look like a real state before the first sync | Act only after the first `OnStateChange`; check `seatCount > 0`, `rosterVersion ≥ 1` |
| F3 | The WebSocket does not need `_authToken` (HTTP Bearer is enough) | Clear `Http.AuthToken` after the `JoinOrCreate` await (verified); either placement works |
| F4 | `Leave()` and server removal both report 4000 | Track "leave requested" locally before branching on 4000 |
| F5 | The SDK default auto-reconnects for about 2 minutes on 1006 | Set `room.Reconnection.Enabled = false` right after joining (verified) until M2.5 |
| F6 | `welcome` arrives very early | Handlers registered immediately after the `JoinOrCreate` await received it in every run (the continuation runs inline). U-1 must register before any other `await` |
| F7 | The typed SDK msgpack path (`OnMessage<T>`) works for flat messages in the Editor | The live client should keep the dictionary → DTO path (handles events, previews, absent keys); the typed path is only an option for flat messages, pending the device digests |
| F8 | `link.xml` keeps about 1.1 MB of IL2CPP code at Medium | Keep it (promote to `Assets/link.xml` in U-1, U2-D7); the device runs of the Medium builds decide whether it is required |
| R-B | MCP test runner side effect on `EditorSettings.asset` | Check and restore after every PlayMode run (done 3× here) |

---

## 7. Owner decisions

| # | Decision |
|---|---|
| D-U2-1 | GameDevWare.Serialization licence (Asset Store EULA) inside the SDK: accept for release, or seek clarification |
| D-U2-2 | Run the device procedure (§5) on the dedicated test phone to complete S4/S8/S10/S11, then freeze the SDK pin |
| D-U2-3 | If cleartext is refused on the device: approve a debug-only network-security config for the dev hosts in U-1 |
| D-U2-4 | Keep or remove the explicit `managedStrippingLevel: Android: 4` line (identical behaviour) |
