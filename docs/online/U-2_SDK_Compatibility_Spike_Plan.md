# U-2 — Colyseus C# SDK Compatibility Spike: Implementation Plan

**Revision:** r2 · **Date:** 2026-12-02 · **Status:** APPROVED for implementation (U-2 only).

**Revision history**

| Rev | Date | Change |
|---|---|---|
| r1 | 2026-12-02 | First proposal |
| r2 | 2026-12-02 | Owner approval of r1 and of U2-D1…U2-D7 with three corrections: **S7** has explicit 4000/4001/4002/1006 tests with automatic reconnection disabled; **S6** codes verified against the server implementation (`bbf587e`) and contract (§5 S6 table); **S4** requires identical decoding of the same real fixtures in the Editor and on ARM64 Android (digest comparison). Connectivity and device rules recorded (§4). Baseline corrections recorded (§1). Decisions recorded as approved (§10).

**Inputs:**
- Unity multiplayer readiness assessment (2026-12-02), whose 11 decisions the owner approved with conditions.
- Server contract `Zellige-server/docs/contracts/Unity_Client_Contract.md` (contractVersion **1.1.0**, `PROTOCOL_VERSION` 1, server HEAD `bbf587e`).
- Live Unity baseline (§1).

**Purpose:** prove, before any production online code is written, that the Colyseus C# SDK candidate can do everything U-1 needs in **this** project:
- in the Editor;
- in an **ARM64 IL2CPP Android** build;
- against the **real M2.4 server**.

At the end the SDK is either accepted (and the pin frozen) or rejected, with evidence.

---

## 1. Baseline (verified live, 2026-12-02)

| Item | Value | How verified |
|---|---|---|
| Editor | Unity **2022.3.62f3**, instance `ronda_game@165cbc49b0a2ec82`, project root `C:/Users/gi-il/ZelligeRondaGame/Ronda_gamedev_project/ronda_game` | Unity MCP `mcpforunity://instances`, `project/info` |
| Active build target | Android | MCP `execute_code` (read-only) |
| Scenes in build | 0 `Assets/Zellige/Scenes/Lobby.unity`, 1 `Assets/Zellige/Scenes/Game.unity` | MCP `manage_scene get_build_settings` |
| Lobby hierarchy | `EventSystem`, `Main Camera`, `Lobby Canvas` [LobbyScreen, BackButtonRouter] containing 3 mode cards (VsComputer → Play Button; Online1v1 / Online2v2 → Coming Soon Button) and Quit Dialog; 1 EventSystem, 1 root canvas, 1 router | MCP hierarchy walk |
| Game hierarchy | `Main Camera`, `Game` [GameController], `EventSystem`, `Zellige Canvas` [GameScreen, SoundFx, BackButtonRouter] with panels, scoreboard, card areas, result overlay (Play Again, Lobby Button), Quit Dialog, Leave Match Dialog; 1 / 1 / 1 | MCP hierarchy walk |
| Scripting backend / arch | IL2CPP, **ARM64** only, IL2CPP config Release | MCP |
| Managed stripping (Android) | **Minimal**; `stripEngineCode = true` | MCP |
| API compatibility | `NET_Standard_2_0` as reported by the 2022.3 API (YAML value 6, the .NET Standard profile) | MCP |
| Min / target SDK | 26 / Auto | MCP |
| Internet permission | `forceInternetPermission = false`; no custom `AndroidManifest.xml` | MCP |
| Cleartext | `insecureHttpOption = NotAllowed`; no `network_security_config.xml` | MCP |
| `link.xml` | none anywhere under `Assets` | MCP |
| Development build flag | off | MCP |
| Packages (direct) | No networking package. Git: `com.coplaydev.unity-mcp` 10.3.0. Registry: test-framework 1.1.33, textmeshpro 3.0.7, ugui, timeline, visualscripting, ide.*, collab-proxy | MCP `PackageManager.Client.List` |
| Assemblies | `Zellige.Core`, `Zellige.AI`, `Zellige.Game`, `Zellige.Editor`, `Zellige.Tests.EditMode`, `Zellige.Tests.PlayMode` | MCP `CompilationPipeline` |
| Console | 0 errors, 0 warnings (before and after the test runs) | MCP `read_console` |
| EditMode | **279 / 279 passed**, 0 failed, 0 skipped (5.9 s) | MCP `run_tests` |
| Golden master | `DefaultRules_AiVersusAi_…` and `DefaultRules_RandomPlayers_…` **passed**; fingerprints `7ff012fe113351e9` (8563 events) / `390f3d5d08a2cfb2` (12722), unchanged since `315f0ad` | MCP `run_tests` (filtered) |
| PlayMode | **10 / 10 passed** (22.0 s) | MCP `run_tests` |

**Tooling note.** This Claude Code session reached the Unity MCP server (`mcp-for-unity-server` 3.4.12 at `http://127.0.0.1:8080/mcp`) over its MCP HTTP endpoint directly, because the server is registered only for the old project path `C:/Users/gi-il/Ronda_gamedev_project`. Register it for `C:/Users/gi-il/ZelligeRondaGame/Ronda_gamedev_project` before the spike (decision U2-D1).

**Side effect found and corrected (r2).** The MCP PlayMode test run turned on `m_EnterPlayModeOptionsEnabled` in `ProjectSettings/EditorSettings.asset` (0 → 1) and did not restore it. Proof that the test run caused it:
- before the run, `git status` showed no change to that file;
- a read-only MCP query reported the setting off.

The diff against HEAD was exactly that one line. With the owner's authorisation it was restored through the Editor API (`EditorSettings.enterPlayModeOptionsEnabled = false`, then `AssetDatabase.SaveAssets()`). The file is now identical to HEAD; nothing else was touched.

**MCP registration (r2).** Unity MCP is now registered for this project path (`claude mcp add --transport http --scope local UnityMCP http://127.0.0.1:8080/mcp`, which wrote `~/.claude.json` for `C:/Users/gi-il/ZelligeRondaGame/Ronda_gamedev_project`). The tools load at the next Claude Code session start. Until then the spike uses the same server through its MCP HTTP endpoint.

**Rule for every MCP test run during the spike:** run `git diff --stat ronda_game/ProjectSettings` afterwards, and restore any change the run caused (R11).

---

## 2. Scope

**In scope**
- the 12 verification items of the brief;
- the auth-token lifetime test;
- recording real payloads for U-1 unit tests.

**Out of scope (not done in U-2)**
- **No game code touched:** no changes to `Zellige.Core`, `Zellige.AI`, `Zellige.Game`, `Lobby.unity`, `Game.unity`, `GameController` or `GameScreen`.
- **No production code:** no online lobby panel, no `OnlineGameController`, no `ICredentialStore`. Those are U-1. The spike uses a throwaway in-memory credential holder.
- **Unchanged:** no change to the package identifier or display name; no server-repository change.
- **Not done:** no release builds; no Play Store upload.
- **Message buffering across the real Lobby → Game scene transition is not tested** (see §5, S7). The spike uses one isolated scene. Buffering is tested in U-1 with the real transition.

---

## 3. Design of the spike (isolation first)

Everything the spike adds lives where it can be deleted in one step:

```
ronda_game/Assets/ZelligeSpike/                 (new; deleted or kept at the end, decision U2-D5)
  Zellige.Spike.asmdef                          references ColyseusSDK only (NOT referenced by any Zellige.* asmdef)
  Generated/                                    schema-codegen output: RondaRoomState.cs, SeatState.cs (+ header with server commit)
  Dto/                                          [Preserve] message DTOs for contract 1.1.0 (welcome, presence, command_result,
                                                match_snapshot, match_events envelope, turn_options, match_finished, …)
  Decode/PayloadDecoder.cs                      dictionary → DTO, events by "type", capturePreviews, signed ints
  SpikeRunner.cs                                MonoBehaviour: runs S1–S8 steps, writes a log + capture files
  SpikeHttp.cs                                  dedicated UnityWebRequest client for /api/v1 (approved direction)
  Scenes/U2Spike.unity                          one canvas, a text log, buttons per step (NOT added to Build Settings)
  link.xml                                      preserves ColyseusSDK, colyseus.nativewebsocket, Zellige.Spike
  Editor/Zellige.Spike.Editor.asmdef
  Editor/SpikeBuild.cs                          builds the APK from U2Spike.unity only, with explicit BuildPlayerOptions;
                                                sets the stripping level per build and RESTORES it afterwards
tools/u2-spike-bot/                             (new, repo root, outside the Unity project and outside the server repo)
  package.json, package-lock.json               @colyseus/sdk 0.18.10 pinned exactly (same as the server's devDependency)
  bot.mjs                                       independent second client: guest → session → joinOrCreate → Ready →
                                                plays the first card of each turn_options.legalCardIds (no rules logic)
docs/online/
  U-2_SDK_Compatibility_Spike_Report.md         the results (deliverable)
  u2_captures/*.json                            real server payloads, tokens/guestIds redacted (inputs to U-1 tests)
```

**Why a separate scene and build script:**
- `EditorBuildSettings` stays exactly as it is (Lobby 0, Game 1).
- The APK is built with an explicit `BuildPlayerOptions.scenes = { U2Spike.unity }` and `BuildOptions.Development`, without changing the persisted development-build flag.

**Why a Node bot as the second client:**
- It is independent of the Unity client under test, so it cannot hide a shared bug.
- It uses the same SDK family the server's own tests use.
- It lives outside both repositories' production code.
- A second phone is the alternative (U2-D4).

**No Ronda rules in either client.** Both play only cards from `turn_options.legalCardIds`, or from the snapshot's `legalCardIds`.

---

## 4. Prerequisites (owner or environment)

1. **U2-D1 (done in r2):** Unity MCP registered for this project path, and the Unity Editor open on `ronda_game`.

**Connectivity rules (owner, r2):**
- The first phone test uses the **local Windows development server through `adb reverse tcp:2567 tcp:2567`**.
- LAN connectivity is a **separate** test (S10b). It may add a narrowly scoped Windows Firewall rule: inbound TCP 2567, private profile only, local subnet only, named `Zellige U2 spike dev server`, removed at the end of the spike.
- **No change to OCI, DNS, Cloudflare or any public networking.**

**Device rules (owner, r2):**
- A **dedicated test phone** only, because the spike APK shares the package ID `com.pyramidStudio.Zellige`.
- The package ID and application display name are **not** changed.
2. **Local server on the development PC,** following the server README:
   - a development guest-token secret file **outside both repositories**;
   - `GUEST_TOKEN_KID=dev-1`, `GUEST_TOKEN_SECRET_FILE=…`, `npm.cmd start`;
   - default port 2567.
   - **No server code or config change.**
3. **Windows firewall rule** for inbound TCP 2567 on the private network only. Needed only for the device stage. The owner may prefer `adb reverse tcp:2567 tcp:2567` (USB) instead (U2-D3).
4. **Hardware and tools:**
   - an Android device (ARM64, Android 8.0/API 26 or later) with USB debugging; `adb` available;
   - Node.js ≥ 22 (the server requirement) for the bot.
5. **The owner reverts the EditorSettings side effect** (§9), so the spike starts from a clean tree apart from the icon files.

---

## 5. Stages, procedures and acceptance criteria

Each stage records its evidence in the report: commands, logs, captures and screenshots. A stage that fails stops the spike, and the result is reported before anything else is attempted.

### S0 — Pre-flight (no changes)
- **Procedure:**
  - `git status` in both repositories;
  - MCP: console clean, EditMode 279/279, PlayMode 10/10, golden master passing;
  - record the server HEAD (`bbf587e` or later) and `PROTOCOL_VERSION`.
- **Accept:** the baseline equals §1, and the only untracked files are the app-icon files.

### S1 — Pinned SDK installation and package integrity (item 1, item 12)
- **Procedure:**
  1. Add exactly one manifest line: `"io.colyseus.sdk": "https://github.com/colyseus/colyseus-unity-sdk.git#b7e379db6b57"`.
  2. Let Unity resolve the package.
  3. Record `packages-lock.json`: the resolved **full commit hash** must start with `b7e379db6b57`.
  4. Verify the package version is `0.18.11` and its assemblies are `ColyseusSDK` + `colyseus.nativewebsocket` (and `Colyseus.Editor`).
  5. Check the console.
  6. **Licence review:** read the SDK `LICENSE` (MIT); identify and read the licences of the bundled **GameDevWare.Serialization** and **NativeWebSocket** sources; list every third-party file in the package.
  7. Check that the SDK's Editor tooling (Game Server panel, codegen window) starts nothing automatically.
- **Accept:**
  - resolves to the pinned commit;
  - 0 compile errors;
  - EditMode 279/279 and PlayMode 10/10 still pass;
  - licences are compatible with a closed-source commercial Android app and recorded;
  - no new **Build Settings** scenes or **Project Settings** changes caused by the package.

### S2 — Schema generation and roster decoding (item 2)
- **Procedure:**
  1. Run the server's own `schema-codegen` (from `Zellige-server/node_modules`, **read-only use**, output written only to the Unity spike folder) on `src/rooms/schema/RondaRoomState.ts` → `--csharp --namespace Zellige.Spike.Generated`.
  2. Record the exact command and the server commit in a header.
  3. Join a room (S6) with the bot.
  4. Assert in the Unity log the decoded `phase`, `visibility`, `seatCount = 2`, `rosterVersion`, `rulesetVersion = 1`, and `seats[i] = {seat, displayName, connected, ready}`.
  5. Assert that roster changes arrive through state callbacks: join, Ready on/off, bot leaves.
- **Accept:** every field matches the server's view (bot log); no `SCHEMA_MISMATCH`; `Waiting → InProgress → Finished` observed.
- **Fallback:** if the Schema 5 builder syntax does not generate correctly, test `DynamicSchema` for the roster, and record the impact on U-1.

### S3 — Typed message and mixed-event decoding (item 3)
- **Procedure:**
  1. Register `OnMessage<T>` handlers for `welcome`, `presence`, `command_result`, `match_snapshot`, `match_events`, `turn_options`, `match_finished`, `matchmaking_timeout` and `ready_timeout`.
  2. For `match_events`, decode `events` as a list of dictionaries, dispatch on `type` to all **8** projected event kinds, and log unknown kinds without failing.
  3. Save every raw payload (msgpack decoded to JSON, tokens redacted) to `docs/online/u2_captures/`.
- **Accept:**
  - all 9 live message types decode in the Editor and on the device;
  - all 8 event kinds are seen at least once over the scripted matches; `announcementsResolved`, `deckTallied` and `matchEnded` are required (run more matches if one is missing);
  - an injected unknown event kind (in a unit test from a capture) is skipped.

### S4 — Optional keys, signed integers, capturePreviews (item 4)
- **Procedure:**
  1. Write EditMode tests in the spike assembly using the S3 captures. The spike assembly gets an EditMode test asmdef `Zellige.Spike.Tests`, kept out of the existing suites so the 279 stay unchanged.
  2. **Optional keys absent:** `code`, `expectedSeq`, `sealed`, `roster`, `result`.
  3. **Optional keys present:** `sealed` on a successful announce; `ROSTER_CHANGED` + `roster` (provoked by bot leave/join during Ready); `result` in a snapshot from `resync` during the 30 s linger.
  4. **Signed values:** `-1` for `winner`, `leftoverTo`, `lastCapturer` and `winnerSeat` (the `abandoned` path, S8).
  5. **Integer widths:** msgpack may decode values as byte, sbyte, short, int, long or double; all go through one conversion helper.
  6. **`capturePreviews`:** keys are strings and become ints; values are arrays and become int lists; an empty array means a drop.
7. **Identical decoding, Editor vs ARM64 Android (r2 correction).**
   1. The real payload fixtures in `docs/online/u2_captures/` are captured from the live server as **raw msgpack bytes**. The original bytes are kept (`*.msgpack`), plus a JSON view for reading.
   2. They are copied into the spike as `Assets/ZelligeSpike/Fixtures/*.bytes` (TextAssets), so the APK contains exactly the same bytes as the Editor test.
   3. A `FixtureDecodeCheck` runs the **same decoder code path** the live client uses: SDK msgpack → spike DTO → canonical text dump. The dump is fixed-format, invariant culture, keys sorted, and explicitly records null, absent and -1.
   4. It computes a SHA-256 of each dump and of all dumps together.
   5. It runs in the Editor (EditMode test **and** in the spike scene in Play mode) and on the device (spike scene, `adb logcat` + a file pulled with `adb pull`).
   6. The two digest lists are compared line by line in the report.
- **Accept:**
  - every case passes in the Editor;
  - for **every** fixture, the canonical dump digest is **identical** in the Editor and on the ARM64 IL2CPP device, at Minimal and at Medium stripping;
  - any difference is a failure, investigated down to the field;
  - no exception on an absent key.

### S5 — Guest, refresh and session token (item 5)
- **Procedure,** using the dedicated `UnityWebRequest` client (`SpikeHttp`):
  1. `POST /api/v1/guest {clientVersion: Application.version, platform: "editor" | "android"}` → `{guestId, token, expiresAt}`.
  2. `POST /api/v1/guest/refresh {}` (Bearer) → same `guestId`, new token.
  3. `POST /api/v1/session {}` (Bearer) → `{joinToken, expiresInSeconds: 600}`.
  4. **Negative cases:** missing body or extra key → `400 INVALID_REQUEST`; bad bearer → `401 AUTH_INVALID`.
  5. Confirm `Content-Type: application/json` and exact-key bodies; read error names from the body `{"error": …}`.
  6. Confirm **no token appears in any log line**: the log redacts tokens to their last 4 characters.
- **Accept:** all succeed in the Editor and on the device; negative cases give the contract's codes; no token is printed.

### S6 — Matchmaking authentication over HTTP and WebSocket, including the token lifetime test (item 6)
**Source facts** (SDK at `b7e379db6b57`):
- `HTTP.cs:91-93` adds `Authorization: Bearer <Http.AuthToken>` to the matchmaking request.
- `Client.cs:394-396` adds `_authToken=<Http.AuthToken>` to the WebSocket URL inside `ConsumeSeatReservation`, after the HTTP response.
- So `Http.AuthToken` is read **twice** during one `JoinOrCreate`.

**Procedure:**
1. **Main path:**
   - fresh join token;
   - `client.Http.AuthToken = joinToken`;
   - `await client.JoinOrCreate<RondaRoomState>("ronda_1v1", {protocolVersion: 1, displayName, visibility: "public"})`;
   - **immediately after the await returns:** `client.Http.AuthToken = null` and discard the join token;
   - then play the whole match (S9).
   - **Assert:** the room stays connected and every later message arrives. Clearing the token does not affect an open connection.
2. **Token cleared too early (negative):** clear `Http.AuthToken` from another task after the HTTP response but before the socket opens. Record whether the server accepts the socket without `_authToken`; this tells U-1 whether the clear may happen earlier. This is the only place where SDK internals matter.
3. **Error-code cases, verified against the server before use (r2 correction).**

   **Server checks, in order** (`src/identity/matchmakingAuth.ts`, server HEAD `bbf587e`), run synchronously in `onAuth`:
   1. token present → 7101;
   2–4. token valid → 7102 / 7103;
   5a. options is a plain object → 7109;
   5b. `protocolVersion === 1` → 7105;
   5c. draining → 7107;
   5d. guest holds no reservation → 7106;
   5e. `displayName` valid → 7109;
   6. single-use `consume()` → 7104 / 7113.

   Separately, `RondaRoom.onCreate` refuses a visibility other than `"public"` with 7109.

   **Codes** (`AUTH_COLYSEUS_CODE` in `src/protocol/authErrors.ts`). With `standardHttpStatus = false`, the matchmaking body is `{code, error}` and its HTTP status is mapped by `matchmakingHttpStatus` (`src/protocol/authErrors.ts`):

   | Case | Exact procedure (preconditions matter) | Code / name | HTTP status | Server evidence |
   |---|---|---|---|---|
   | 6-3a No token | `Http.AuthToken = null`, `JoinOrCreate` | **7101** `AUTH_REQUIRED` | 401 | `matchmakingAuth.ts:62`; contract §8 |
   | 6-3b Reused token | Join with token T (succeeds) → consented `Leave()` in `Waiting` (frees the reservation) → `JoinOrCreate` again with **the same T**. While the guest is still seated, the same replay gives 7106 instead, because step 5d precedes consumption. | **7104** `JOIN_TOKEN_CONSUMED` | 401 | `joinTokens.ts:168-169`; `test/integration/joinTokens.test.ts` "JI-1 replay … after its leave → 7104" |
   | 6-3c Bad protocol | Fresh token, `protocolVersion: 2` | **7105** `UPDATE_REQUIRED` | 426 | `matchmakingAuth.ts:69`; `test/integration/errors.test.ts:168` |
   | 6-3d Same guest twice | Unity seated with token T1 → `/session` again for the **same guest** → `JoinOrCreate` with T2 | **7106** `ALREADY_IN_MATCH` | 409 | `matchmakingAuth.ts:78`, `composition.ts:169`; `test/integration/duplicateGuest.test.ts` |
   | 6-3e Bad options (a) | Fresh token, `visibility: "private"` (the `visibility` filter never matches a public room, so a room is created and `onCreate` refuses it) | **7109** `INVALID_OPTIONS` | 400 | `RondaRoom.ts:116`; `test/integration/lifecycle.test.ts:183`, `errors.test.ts:171` |
   | 6-3f Bad options (b) | Fresh token, `displayName: 42` (not a string) | **7109** `INVALID_OPTIONS` | 400 | `matchmakingAuth.ts:82`, `displayName.ts:7`; `joinTokens.test.ts:252` |

   **Token consumption per case,** recorded because the contract says to discard the token after any outcome:
   - 7101, 7105, 7106 and both 7109 cases fail **before** step 6, so the server never consumes the token;
   - 7104 is a token consumed earlier.
   - The spike records this, but the client rule stays "discard the join token after any outcome" (contract §2.3, §4).
4. **Stored token side effect:** `PlayerPrefs["AuthToken"]` is still absent after the run. The SDK's `Auth` only writes it in its own auth flow, which the spike does not use.
5. **The error code comes from the body**, not the HTTP status (the server keeps `standardHttpStatus = false`, decision R5-4). For every case record:
   - `HttpException.StatusCode` or `MatchMakeException.Code`, as the SDK returns it;
   - the raw HTTP status;
   - `HttpException.Body`.

   The SDK must report the 71xx code (from the body), not 401/426/409/400.

**Accept:**
- the main path completes a full match with the token cleared after the await;
- each case 6-3a…6-3f gives exactly the code in the table through the SDK's exception;
- the raw body matches `{code, error}`;
- `PlayerPrefs` has no `AuthToken` key;
- the result of the "cleared too early" case is documented;
- **if any observed code differs from the table, stop and report it.** It is a contract or implementation discrepancy, not something the spike adapts to.

### S7 — Close codes and disabled automatic reconnection (item 7)

**Source facts** (SDK `Room.cs` at `b7e379db6b57`):
- Only close codes **1005, 1006, 1001 and 4010** go to `OnDrop` → `HandleReconnection`.
- Every other code goes straight to `Finish(code)` → `OnLeave` once.
- `HandleReconnection` with `Reconnection.Enabled == false` calls `Finish(code)` with no retry (`Room.cs:1262-1266`).

**Explicit tests (r2 correction).** One test per required code, each repeated in the Editor and on the device:

| Test | Code | Provoke | Expected, with `Reconnection.Enabled = false` set right after the join |
|---|---|---|---|
| S7-4000 | **4000** | (a) Ready timeout: bot joins, Unity never Ready for 60 s; (b) end of the 30 s `Finished` linger after a normal match | `ready_timeout {}` (a) or nothing extra (b), then exactly one `OnLeave(4000)`; **no** `OnDrop`, **no** `OnReconnect`, no reconnect request in the server log |
| S7-4001 | **4001** | Graceful server stop (Ctrl+C on `npm start`) while Unity sits in a `Waiting` room | exactly one `OnLeave(4001)`; no `OnDrop`, no retries |
| S7-4002 | **4002** | Unity sends an unregistered message type (`room.Send("u2_unknown", {})`) during `Waiting` | exactly one `OnLeave(4002)`; no retries |
| S7-1006 | **1006** | Abnormal drop during play: kill the server process (no graceful close) or turn on airplane mode on the device | exactly one `OnLeave(1006)`. `OnDrop` may fire first (the SDK reports the drop), but **no** reconnection attempt is made: `Reconnection.IsReconnecting` stays false, `OnReconnect` never fires, and the server or proxy log shows no `reconnect` request. |
| S7-1006-control | 1006 | Same as above with `Reconnection.Enabled = true` (the default), Editor only | `OnDrop`, then retries that fail (M2.4 has no reconnection), then `OnLeave`. This documents what would happen without the setting. |

- **Instrumentation:** each test counts `OnDrop`, `OnReconnect`, `OnLeave` and `OnError` calls and reads `room.Reconnection.IsReconnecting` and `RetryCount` 10 s after the close.
- **Accept:** for 4000, 4001, 4002 and 1006 with reconnection disabled:
  - `OnLeave` count = 1 with the expected code;
  - `OnReconnect` count = 0, `RetryCount` = 0;
  - no reconnect traffic.
- **Further cases** (also run, same criteria):

| Case | How | Expected |
|---|---|---|
| `4000` waiting TTL | Unity alone in a public room for 120 s | `matchmaking_timeout {}` then `OnLeave(4000)`; no retry |
| `4000` Ready timeout | Bot joins, Unity never presses Ready for 60 s | `ready_timeout {}` then `OnLeave(4000)` |
| `4000` linger end | Normal match end + 30 s | `OnLeave(4000)` |
| `4000` abort | Bot disconnects during play | `match_finished {abandoned, -1}` then `OnLeave(4000)` |
| `4002` | Unity sends an unknown message type | `OnLeave(4002)` |
| `4001` | Stop the server (Ctrl+C, graceful) during a waiting room | `OnLeave(4001)`; no retry |
| `1006` (abnormal) | Kill the server process / disable Wi-Fi on the device mid-match | `OnLeave` (not `OnDrop` + retries) because `Reconnection.Enabled = false`; **no** reconnect attempt in the server log |

- **Control run:** repeat the `1006` case once with `Reconnection.Enabled = true` (the default) to show what the SDK would do. Expect `OnDrop` and retries that fail, since reconnection does not exist in M2.4.
- **Accept:**
  - every case ends in exactly **one** `OnLeave`, with the expected code;
  - with reconnection disabled, the server log shows **zero** reconnect attempts.

### S8 — Main-thread callbacks (item 8)
- **Procedure:**
  - in every SDK callback (`OnMessage`, `OnStateChange`, schema callbacks, `OnLeave`, `OnError`), record `Thread.CurrentThread.ManagedThreadId` against the id captured in `Awake`;
  - touch a `TMP_Text` in each callback;
  - do this in the Editor and in the device build.
- **Accept:** 100 % of callbacks on the main thread on both platforms; no `UnityException: … can only be called from the main thread`.

### S9 — Complete scripted match against an independent client (item 11)
- **Procedure:**
  - Unity (Editor first, then the device) against `tools/u2-spike-bot`;
  - both send Ready with the displayed `rosterVersion` → `match_snapshot` → `match_events 1..N`;
  - each client plays the first legal card from its latest `turn_options` on its turn, and occasionally sends `announce` for `announceableRanks[0]` when the window is open;
  - **commands:** one in flight, one shared `seq` counter, same `seq` reused on `RATE_LIMITED`;
  - each side keeps a model built **only** from snapshot + events + turn_options;
  - at `match_finished {normal}`, compare: both clients' `scores` and `winnerSeat`; `finalEventSeq` equals the last event seq seen; and the snapshot from a `resync` during the linger equals each client's model.
  - **Repeat:** 3 matches in the Editor and 2 on the device. Unity must be seat 0 in at least one match and seat 1 in at least one.
- **Accept:**
  - every match reaches `normal`;
  - scores and winner agree on both clients and match the server log;
  - no `SEQ_GAP`, `SEQ_CONFLICT` or `COMMAND_LIMIT`;
  - **no rules code in either client** (code review).

### S10 — ARM64 Android IL2CPP build (item 9)
- **Procedure:**
  1. In the Editor, set `PlayerSettings.insecureHttpOption = DevelopmentOnly` (approved direction). This is the **only** persisted ProjectSettings change of the spike.
  2. `SpikeBuild` builds `Builds/U2Spike_minimal.apk` from `U2Spike.unity` only, with `BuildOptions.Development`.
  3. Install with `adb install -r` on the **dedicated test phone**.
     - **S10a (first):** `adb reverse tcp:2567 tcp:2567`, with the APK pointed at `http://localhost:2567` / `ws://localhost:2567`.
     - **S10b (separately):** the PC's LAN IP. Add the narrowly scoped firewall rule from §4 only if the connection is refused, remove it at the end, and record its exact command in the report.
  4. Run S5–S9 on the device. Pull the log with `adb logcat -s Unity`.
  5. **Internet permission:** inspect the built APK's merged manifest (`aapt dump permissions` or `apkanalyzer manifest permissions`) for `android.permission.INTERNET`, and record whether Unity added it automatically because of `UnityWebRequest`.
  6. **Cleartext:** confirm the development APK allows `http://` and `ws://` to the dev server. Build one APK **without** `Development` and confirm it **refuses** cleartext, which proves the release-safe setting.
- **Accept:**
  - the APK builds with 0 errors;
  - the INTERNET permission is present (otherwise record that forcing it is required);
  - the development build connects and the non-development build refuses cleartext;
  - S5–S9 pass on the device.
- **Package ID:** the spike APK carries the same package ID `com.pyramidStudio.Zellige` (unchanged) and replaces any Zellige build on the device. **Install it only on the dedicated test phone** (U2-D6, owner rule r2).

### S11 — Minimal vs Medium stripping (item 10)
- **Procedure:**
  1. `SpikeBuild` builds two development APKs, stripping **Minimal** (current setting) and **Medium**, both with the spike `link.xml` and `[Preserve]` DTOs.
  2. It restores the original level (Minimal) afterwards. `git diff ProjectSettings` must then show only the `insecureHttpOption` line.
  3. Run S2, S3, S4 (device decode of captures) and one S9 match on each APK.
  4. **Diagnostic build:** one extra Medium APK **without** `link.xml`, to learn whether the file is actually needed (SDK issue #135: Schema default constructors stripped at Medium or higher).
- **Accept:**
  - **Minimal + link.xml** passes everything;
  - **Medium + link.xml** passes everything;
  - the without-link.xml result is documented;
  - the stripping level is unchanged after the spike.

### S12 — Close-out
- **Procedure:**
  1. Write `docs/online/U-2_SDK_Compatibility_Spike_Report.md`: pass/fail per item, evidence, final SDK pin, required `link.xml` content, licence findings, open issues, recommendations for U-1.
  2. Re-run the full EditMode and PlayMode suites (279 + 10, plus the spike's own tests counted separately) and confirm the golden master.
  3. List every changed file with `git status`.
- **Accept:** the report is complete; the existing suites are unchanged and green; the file list equals §7.

---

## 6. Deliverables

1. `docs/online/U-2_SDK_Compatibility_Spike_Report.md`, with:
   - the verdict: **ACCEPT** SDK 0.18.11 @ `b7e379db6b57`, or **REJECT** with reasons;
   - a pass/fail table for items 1–12 and the token-lifetime test;
   - the required `link.xml`, and whether Medium stripping is safe;
   - the Internet permission and cleartext findings;
   - the licence table;
   - captured payloads, as U-1 test inputs;
   - SDK issues or quirks for U-1, e.g. where the token may be cleared and what happens on `1006`.
2. `docs/online/u2_captures/*.json`: redacted real payloads for every live message type and all 8 event kinds.
3. Spike code (`Assets/ZelligeSpike/`, `tools/u2-spike-bot/`), kept or deleted per U2-D5.
4. Test evidence: the Unity console and `adb logcat` excerpts, the bot log, and the server log excerpts (no tokens).

---

## 7. Files expected to change during the authorised spike

| File | Change | Persisted? |
|---|---|---|
| `ronda_game/Packages/manifest.json` | **+1 line**: `io.colyseus.sdk` git URL pinned to `#b7e379db6b57` | yes |
| `ronda_game/Packages/packages-lock.json` | Unity adds the resolved SDK entry and its hash | yes (generated) |
| `ronda_game/ProjectSettings/ProjectSettings.asset` | `insecureHttpOption: 0 → 1` (DevelopmentOnly). Stripping changes are temporary and restored. | yes, one line |
| `ronda_game/Assets/ZelligeSpike/**` (+ `.meta` files) | new: asmdefs, generated Schema, DTOs, decoder, runner, scene, `link.xml`, Editor build script, spike EditMode tests, `Fixtures/*.bytes` (raw msgpack copies of the captures, r2) | per U2-D5 |
| `tools/u2-spike-bot/package.json`, `package-lock.json`, `bot.mjs` | new Node bot | per U2-D5 |
| `.gitignore` | add `tools/u2-spike-bot/node_modules/` (not covered today) | yes |
| `docs/online/U-2_SDK_Compatibility_Spike_Report.md`, `docs/online/u2_captures/*.msgpack` + `*.json` (redacted) | new | yes |
| `Builds/U2Spike_*.apk` | build outputs | **no** (`Builds/` and `*.apk` are ignored) |

**Must not change:**
- `Assets/Zellige/**` (all scripts, scenes, tests);
- `ProjectSettings/EditorBuildSettings.asset`;
- the package ID, product name or version;
- any other `ProjectSettings` value;
- the app-icon files under `Assets/imgs/`;
- the server repository.

`EditorSettings.asset`: see §9; the spike must not add another change to it.

---

## 8. Risks

| # | Risk | L / I | Mitigation in the spike |
|--:|---|---|---|
| R1 | IL2CPP strips Schema constructors or DTO members (issue #135 open; #204 device deserialisation failure) | M / H | `link.xml` + `[Preserve]`; S11 builds both levels and a diagnostic build without `link.xml` |
| R2 | Schema 5 builder syntax (`schema({...}, "Name")`) generates wrong C# | L / H | S2; fallback `DynamicSchema` |
| R3 | msgpack integer widths / doubles break typed DTOs | M / M | One conversion helper; S4 tests from real captures |
| R4 | The WebSocket `_authToken` is read after HTTP: clearing the token too early breaks the join | M / M | S6 cases 1–2 define the safe point (after the `JoinOrCreate` await) |
| R5 | `1006` triggers SDK retries that the M2.4 server always refuses | H (if enabled) / M | `Reconnection.Enabled = false` right after the join; S7 proves no retries |
| R6 | Cleartext is blocked on the device (`NotAllowed` today) | certain / M | `DevelopmentOnly` + a development build; the non-development build must refuse |
| R7 | Callbacks off the main thread on Android | L / H | S8 thread-id checks on the device |
| R8 | Licence of the bundled GameDevWare / NativeWebSocket code is incompatible | L / H | S1 licence review before anything else |
| R9 | The SDK's Editor tooling (Game Server panel) starts a Node process or changes settings | L / L | S1 step 7 |
| R10 | The spike APK replaces the installed Zellige game on the test phone (same package ID) | certain / L | U2-D6 |
| R11 | MCP test runs change `EditorSettings.asset` (seen today) | observed / L | Check `git diff ProjectSettings` after each MCP test run; owner restores it |
| R12 | The server runs as a single process, and guest reservations can block a quick re-test (`ALREADY_IN_MATCH`) | M / L | Wait for the room to end (linger 30 s / TTL); use distinct guests for the bot and Unity |

---

## 9. Rollback

1. **Remove the SDK:** delete the manifest line, let Unity re-resolve, and revert `packages-lock.json`.
2. **Remove the spike assets:** delete `Assets/ZelligeSpike/` (with `.meta` files) and `tools/u2-spike-bot/`.
3. **Restore `insecureHttpOption`** to `NotAllowed` (one line).
4. **Stripping:** confirm the Android level is `Minimal`. `SpikeBuild` restores it automatically, even if a build fails (try/finally).
5. **Verify:**
   - `git status` shows only the icon files (and the report, if kept);
   - EditMode 279/279, PlayMode 10/10, golden master unchanged.
6. **Device:** uninstall the spike APK (`adb uninstall com.pyramidStudio.Zellige`) and reinstall the normal game build if needed.

**EditorSettings side effect (resolved in r2).** `m_EnterPlayModeOptionsEnabled` was restored to `0` through the Editor; `EditorSettings.asset` now equals HEAD. If an MCP test run changes it again during the spike, restore only that change in the same way and record it.
---

## 10. Decisions (approved by the owner, 2026-12-02)

| # | Decision | Approved outcome |
|--:|---|---|
| U2-D1 | Register Unity MCP for this project path | **Approved; done** (§1) |
| U2-D2 | The spike lives in `Assets/ZelligeSpike/` with its own asmdef and scene, outside Build Settings, built by a spike-only build script | **Approved** |
| U2-D3 | Device connection | **Approved:** `adb reverse` with the local Windows development server first (S10a); LAN tested separately (S10b), with a narrowly scoped local-network firewall rule only if needed; no OCI or public-network change |
| U2-D4 | Second independent client | **Approved:** Node bot `tools/u2-spike-bot` (@colyseus/sdk 0.18.10) |
| U2-D5 | Spike code after U-2 | **Approved:** kept until U-1 replaces it, then deleted; captures and report kept permanently |
| U2-D6 | Device | **Approved:** dedicated test phone only; package ID and display name unchanged |
| U2-D7 | `link.xml` location | **Approved:** `Assets/ZelligeSpike/link.xml` now; promoted to `Assets/link.xml` in U-1 |

**Approved owner corrections (r2):** S7 explicit close-code tests; S6 codes verified against the server; S4 identical Editor/device decoding. All are applied above.

**Scope reminder:** U-2 only. No U-1 work, no offline gameplay change, no server repository change, no staging, commit or push. The untracked app-icon files are preserved.
