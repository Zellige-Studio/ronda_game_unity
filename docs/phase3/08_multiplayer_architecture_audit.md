# Phase 3 / 08 — Multiplayer Architecture & Compatibility Audit (M3-A)

**Milestone:** M3-A — audit and planning only. **Date:** 2026-11-19. **Scope:** 1v1 Online. 2v2 is out of scope (§15). **Status:** awaiting owner review.

**Nothing in this milestone was implemented, installed, deployed, staged or committed.** This report is the only file written.

> **Numbering note.** `docs/phase3/08_ui_ux_design_spec.md` already uses prefix 08. This file was created with the exact path requested; the owner may want to renumber it.

### Labels used throughout

| Label | Meaning |
|---|---|
| **[FACT]** | Verified fact: checked in an official source (linked) or in this repository on 2026-11-19 |
| **[IMPL]** | Existing implementation: what the current code does (file:line given) |
| **[PROPOSED]** | Proposed design: a recommendation, not approved |
| **[ASSUMPTION]** | Unverified assumption: plausible, not checked; each one says how to check it |
| **[OWNER]** | Owner decision required |

---

## 1. Executive summary

1. **Colyseus fits a turn-based, 2-player, hidden-hand card game.** It is MIT-licensed and self-hostable.
   - **[FACT]** The current line is **0.18**: `colyseus` 0.18.12, `@colyseus/core` 0.18.29, `@colyseus/schema` 5.0.50, Unity SDK `io.colyseus.sdk` 0.18.11. It requires **Node.js ≥ 22**.
   - The features we need exist:
     - per-client state visibility (`StateView`);
     - payload validation (`validate()` with zod);
     - seat holding for reconnection (`allowReconnection`);
     - graceful shutdown;
     - a test harness (`@colyseus/testing`).
2. **The main technical risk is rules parity, not networking.**
   - **[IMPL]** The tested rules engine is C# (`Zellige.Core`: about 950 lines including comments, across `RondaGame`, `Card`, `CaptureRules`, `RulesConfig` and `GameEvents`).
   - Colyseus runs TypeScript, so the online rules must be **re-implemented in TypeScript**.
   - **[PROPOSED]** Port the engine to TypeScript and prove parity with **conformance vectors generated from the C# engine**. The engine already produces a canonical, culture-independent event log, and every deck's card order can be rebuilt from that log (§6.3). No engine change is needed for this.
3. **The main product risk is unresolved online rules.** These do not exist offline and must be decided, not invented:
   - announcement timing;
   - turn timers and AFK handling;
   - what an abandoned or disconnected match means for the result;
   - Catch.
4. **[PROPOSED] Architecture:**
   - one Colyseus process on the existing OCI VM;
   - one room type `ronda_1v1` (2 seats, auto-locked when full);
   - an authoritative TypeScript Ronda domain module;
   - public state in Schema; each player's hand visible only to that player through `StateView`; deck, opponent hand and sealed announcements kept server-only;
   - an ordered, per-client **event stream** that drives Unity's existing animation code;
   - access through **`wss://ronda.tahableu.me`**, preferably via the existing Cloudflare Tunnel, so no new inbound port is needed.
   - No Redis or database for the first version.
5. **Unknowns to verify early:**
   - the Unity SDK has not yet been tested in this project's **IL2CPP / ARM64 / Android** build. Its serializer uses reflection, so code stripping is a risk.
   - the facts of the OCI VM.

   Both get early spikes (§15).
6. **Blocking owner decisions:** 4 items before M3-B; the rest before the milestone that needs them (§17).

---

## 2. Current project findings (inspected 2026-11-19)

### 2.1 Repository state

- **Git:**
  - HEAD `a8daa4d` ("Add EditMode and PlayMode tests for Navigation and Match Lifecycle").
  - **Nothing staged.**
  - Working tree:
    - `M ronda_game/ProjectSettings/ProjectSettings.asset`: empty iOS icon slots that Unity added during the L2 Android check build;
    - `?? docs/product/06_l2_lobby_navigation.md`.
  - Both are left untouched.
- **[IMPL] Commit `a8daa4d`** also changed `productName` to `Zllige Ronda game` and the Android package to `com.pyramidStudio.Zellige` (see product/06 §6). This matters for online identity (§9): a different package means a different app and a separate local data store.

### 2.2 Engine and AI (`ronda_game/Assets/Zellige/Scripts/`)

| Item | Finding | Ref |
|---|---|---|
| Engine | **[IMPL]** `RondaGame`: pure C#, assembly `noEngineReferences`, exactly 2 seats (`PlayerCount = 2`). Commands `StartMatch`, `PlayCard`, `Announce`; each returns a list of `GameEvent`. Illegal plays throw. | `Core/RondaGame.cs:12-14, 76, 126-131, 229` |
| Two-seat assumptions | **[IMPL]** `Other(seat) => 1 - seat`, `hands[0]/hands[1]`, contest between seats 0 and 1, `scores[0] >= …` | `RondaGame.cs:248, 141, 349-359, 414-428` |
| Randomness | **[IMPL]** `System.Random(seed)` decides the first dealer and shuffles every deck after the first (Fisher–Yates). Only the **first** deck's order can be injected (`StartMatch(firstDealer, firstDeckOrder)`). | `RondaGame.cs:45, 83, 259-267`; `Core/Card.cs` `Deck.Shuffle` |
| Cards | **[IMPL]** 40-card Spanish deck, ranks 1–7, 10–12. Stable `Card.Id = suit*10 + rankIndex` (0–39), a natural wire format. | `Core/Card.cs` |
| Capture | **[IMPL]** Automatic: same rank, then a consecutive upward chain (7→10), at most one card per rank. Pure function `CaptureRules.FindCaptures` with the H-4 option. | `Core/CaptureRules.cs` |
| Announcements | **[IMPL]** Sealed until the window closes. The window closes after `AnnounceWindowPlays = 2` plays: **a play count, not a timer**. Resolved once; ronda/tringla strength order; 40-point cap (`RondaCannotWin`). | `RondaGame.cs:170-174, 312-347`; `RulesConfig.cs` |
| Configuration | **[IMPL]** `RulesConfig`: verified values, provisional values, and the unverified assumptions H-1…H-10. `Validate()` refuses undefined enum values. | `Core/RulesConfig.cs` |
| Events | **[IMPL]** `DeckStarted`, `DealStarted` (**contains both hands**), `TurnStarted`, `CardPlayed`, `AnnouncementsResolved`, `ScoreAwarded`, `DeckTallied`, `MatchEnded`. | `Core/GameEvents.cs` |
| AI | **[IMPL]** `SimpleAi`: deterministic for a given seed (`System.Random`), reads the engine's public API only, no Unity. A possible server-side **autopilot** if a TypeScript port is approved (D-O-02). | `AI/SimpleAi.cs` |
| Test fixture | **[IMPL]** `RondaGame.FromSetup(GameSetup)`: an internal factory for any mid-match state, visible only to the EditMode tests. | `Core/RondaGame.TestSetup.cs`; `Core/AssemblyInfo.cs` |
| Golden master | **[IMPL]** 40 complete matches (seeds 1–20 AI vs AI, and 20 random-legal), each as a **canonical event log** (`EventLog.Canonical`, invariant culture) with an FNV-1a fingerprint (`7ff012fe113351e9` / 8563 events; `390f3d5d08a2cfb2` / 12722 events). | `Tests/EditMode/GoldenMasterTests.cs:17-55, 67-124` |

### 2.3 Game flow and app layer

| Item | Finding | Ref |
|---|---|---|
| `GameController` | **[IMPL]** Builds the engine and AIs directly (`new RondaGame(new RulesConfig(), seed)`, `new SimpleAi(seed+1)`) with `seed = Environment.TickCount`. Drives `GameScreen` from the event list. Hands every batch to `MatchLifecycle.Observe`. | `Game/GameController.cs:131-134, 176` |
| Seat assumptions in the UI | **[IMPL]** `GameScreen.HumanSeat = 0`, `OpponentSeat = 1`, `PlayerNames = {"You","Nadia"}`. Online, the local player may be seat 1, so the client needs a **seat-relative view**. | `UI/GameScreen.cs:21-23` |
| Modes | **[IMPL]** `MatchMode.Online1v1 = 2` and `Online2v2 = 3` exist, but `IsPlayable` returns true only for `VsComputer`. `MatchConfig.TryCreate` refuses the online modes. | `App/MatchMode.cs:13-32`; `App/MatchSession.cs:41` |
| Lifecycle | **[IMPL]** `MatchSession` (Created → InProgress → Completed / Abandoned), `MatchHandoff`, `MatchLifecycle`: local records only. | `App/MatchSession.cs`; `Game/MatchLifecycle.cs` |
| Local data | **[IMPL]** `AppData.Store` holds JSON in `persistentDataPath/save`: profile (display name, avatar ID), settings, last 20 matches. **No identity secret, nothing online.** | `App/AppData.cs:19-30`; `App/LocalDataStore.cs` |
| Scenes | **[IMPL]** `Lobby.unity` (index 0) and `Game.unity` (1). The online cards are locked as "Coming Soon". | `ProjectSettings/EditorBuildSettings.asset` |
| Android player | **[IMPL]** IL2CPP (`scriptingBackend Android: 1`), **ARM64 only** (`AndroidTargetArchitectures: 2`), min SDK 26, API compatibility .NET Standard 2.1 (`apiCompatibilityLevel: 6`). `ForceInternetPermission: 0`. No managed stripping level set for Android, so Unity's default applies. | `ProjectSettings/ProjectSettings.asset:175, 182, 267, 806-822, 909` |
| Networking code | **[FACT]** No networking APIs or packages in the project (`Packages/manifest.json` has no networking package). | — |

### 2.4 Documentation that is outdated or inconsistent (reported, not edited)

| # | Document | Says | Current reality |
|--:|---|---|---|
| I-1 | `docs/phase3/07_multiplayer_backend_architecture.md` §3.5 | Recommends a custom C#/.NET server (D-S-02). | The owner has selected **Colyseus/TypeScript**. Engine reuse on the server is no longer possible as-is (§6). |
| I-2 | `docs/product/04_online_multiplayer_architecture.md` §4 | Recommends UGS, with custom .NET as the fallback. | Superseded by the owner's selection. |
| I-3 | `docs/product/01_product_decisions.md` D-O-05 / D-S-02 | UNRESOLVED backend platform. | Owner selection (Colyseus on OCI) not yet recorded there. |
| I-4 | `01` D-S-04 / D-S-06 | WebSocket + MessagePack; PostgreSQL + Redis. | Colyseus uses its own binary Schema patches plus message encoding. No database is needed for v1 (§10, §12). |
| I-5 | `01` D-O-11 / D-S-03 | Managed containers, one EU region, nothing provisioned without a cost model. | Self-hosted on an existing OCI VM (region unknown). §12 gives the cost model. |
| I-6 | `product/06` §5 | "No physical device test has been done." | The M3-A brief states that Me vs Computer passed manual testing on a physical Android device. That is not yet recorded in the docs. |
| I-7 | `product/06` §6, brief D10 | Package and display name unchanged in L2. | `a8daa4d` changed both (§2.1). |
| I-8 | `docs/mvp/01` M-31 / M-32 | Announcement window: a 15 s timer (proposed) vs credit timing UNRESOLVED. | The engine uses a 2-play window (§16, R-1). |

---

## 3. Confirmed facts vs assumptions

| Statement | Label | Source |
|---|---|---|
| Colyseus server 0.18.12, core 0.18.29, `engines.node >= 22.x`, MIT | **[FACT]** | npm registry (`registry.npmjs.org/colyseus/latest`, `/@colyseus/core/latest`), 2026-11-19 |
| `@colyseus/schema` 5.0.50; colyseus peer-depends on `^5.0.8`; peer `typescript >= 5.0.0` | **[FACT]** | npm registry |
| `@colyseus/testing` 0.18.6; `@colyseus/sdk` (JS) 0.18.10 | **[FACT]** | npm registry |
| Unity SDK `io.colyseus.sdk` 0.18.11; `"unity": "2019.1"`; no UPM dependencies; MIT; installed from a git URL `#upm`; uses NativeWebSocket; bundles GameDevWare.Serialization | **[FACT]** | [upm package.json](https://raw.githubusercontent.com/colyseus/colyseus-unity-sdk/upm/package.json), [repo](https://github.com/colyseus/colyseus-unity-sdk), [CHANGELOG](https://raw.githubusercontent.com/colyseus/colyseus-unity-sdk/upm/CHANGELOG.md), [Unity getting started](https://docs.colyseus.io/getting-started/unity) |
| Node.js LTS lines on 2026-11-19: v26 "Lithium" (Active LTS since 2026-10-28, end of life 2029-04-30); v24 "Krypton" (Maintenance LTS, end of life 2028-04-30); v22 "Jod" (Maintenance, end of life 2027-04-30) | **[FACT]** | [nodejs/Release schedule.json](https://raw.githubusercontent.com/nodejs/Release/main/schedule.json), [nodejs.org/dist/index.json](https://nodejs.org/dist/index.json) |
| StateView gives per-client visibility; untagged fields are visible to everyone; "not yet optimized for large datasets" | **[FACT]** | [State View](https://docs.colyseus.io/state/view) |
| `allowReconnection(client, seconds \| "manual")` in `onDrop`; the reconnected client keeps `sessionId`, `auth`, `userData` and `view`; the token is refreshed on every connection | **[FACT]** | [Reconnection](https://docs.colyseus.io/room/reconnection) |
| C# SDK automatic reconnection (`room.Reconnection.MaxRetries` 15, `MaxDelay` 5000 ms, `MinUptime` 5000 ms), `OnDrop`, `OnReconnect`, manual `client.Reconnect<T>(token)` | **[FACT]** | [Connection Lifecycle](https://docs.colyseus.io/sdk/connection) |
| `maxClients` (room auto-locked when full), `autoDispose`, `patchRate` 50 ms, `seatReservationTimeout` 15 s, `validate(zod, handler)` (invalid payload → client disconnected with code 4002), `this.clock` timers | **[FACT]** | [Room](https://docs.colyseus.io/room) |
| `onAuth` / `onJoin` / `onDrop` / `onReconnect` / `onLeave` / `onDispose` / `onBeforeShutdown`; SIGTERM disconnects clients with `SERVER_SHUTDOWN` (4001) | **[FACT]** | [Room lifecycle](https://docs.colyseus.io/room/lifecycle), [Deployment](https://docs.colyseus.io/deployment) |
| Production: compile with `tsc`, run with `node`; PM2 in **fork** mode only ("DO NOT use 'cluster' mode"); Nginx needs Upgrade/Connection headers and long timeouts; Redis only for multiple processes | **[FACT]** | [Deployment](https://docs.colyseus.io/deployment), [Scalability](https://docs.colyseus.io/scalability) |
| Cloudflare proxies WebSockets on all plans; it closes idle connections (no number published) and may terminate WebSockets when it deploys | **[FACT]** | [Cloudflare WebSockets](https://developers.cloudflare.com/network/websockets/) |
| Cloudflare Tunnel supports WebSockets | **[FACT]** (official FAQ) | [Cloudflare Tunnel FAQ](https://developers.cloudflare.com/argo-tunnel/faq/) ("Cloudflare Tunnel has full support for Websockets") |
| The Unity SDK works in an IL2CPP, ARM64, managed-stripping Android build of this project | **[ASSUMPTION]** | Not verified. The serializer is reflection-based and the package contains no `link.xml`. Spike S-2 (§15). |
| The SDK's callbacks run on the Unity main thread on Android/IL2CPP | **[ASSUMPTION]** (partly documented: the SDK marshals through `SynchronizationContext`) | Verify in spike S-2 |
| The OCI VM can host one more Node process, and the existing Tunnel can route `ronda.tahableu.me` | **[ASSUMPTION]** | Infrastructure facts missing (§10.4) |
| `tahableu.me` DNS is on Cloudflare | **[ASSUMPTION]** | The owner said they use Cloudflare infrastructure; zone not checked |

---

## 4. Compatibility matrix

| Component | Recommended version | Evidence | Compatibility concerns |
|---|---|---|---|
| **Node.js** | **[PROPOSED] 24.x LTS (Krypton)**, or 26.x LTS **[OWNER]** | Colyseus requires `>= 22.x`. Node 24 is supported until 2028-04-30. Node 26 entered Active LTS on 2026-10-28. | Node 22 reaches end of life on 2027-04-30, too soon for a new service. Node 26 is only three weeks into LTS, and I found no statement that Colyseus 0.18 is tested on it. Prefer 24 now and move to 26 after the CI suite passes on it. Must match the VM's CPU architecture (x86-64 or ARM64 Ampere: both supported by Node; the VM's type is unknown). |
| **Colyseus server** | **[PROPOSED] `colyseus` 0.18.x**, with exact versions locked by `package-lock.json` | npm latest 0.18.12; `@colyseus/core` 0.18.29 | Releases are frequent: `@colyseus/core` 0.18.29 changed error response bodies. Pin exact versions and upgrade deliberately. A new minor version (0.19) would likely need the server, schema and Unity SDK to move together. |
| **@colyseus/schema** | **[PROPOSED] 5.x**, matching the peer range `^5.0.8` (latest 5.0.50) | npm | TypeScript ≥ 5 required. The **C# classes generated from the schema must be regenerated** for every schema change, or the client gets `SCHEMA_MISMATCH` (SDK 0.18.9). |
| **@colyseus/testing** | 0.18.x | npm 0.18.6 | Vitest, Mocha or Jest supported ([unit testing](https://docs.colyseus.io/tools/unit-testing)). |
| **Unity SDK** | **[PROPOSED] `io.colyseus.sdk` 0.18.11, pinned to a commit hash of the `upm` branch** (not the moving `#upm`) | package.json, CHANGELOG | Its CHANGELOG lists breaking error-code alignment in 0.18.11. **No published Unity 2022.3 / IL2CPP / Android test matrix.** The bundled reflection-based serializer is at risk of IL2CPP stripping, and the package has no `link.xml`, so we may need a project-level `Assets/link.xml`. |
| **Unity** | 2022.3.62f3 (existing) | `ProjectVersion.txt`; SDK minimum `2019.1` | Compatible on paper. Uses `async`/`Task`, which is fine with .NET Standard 2.1. On Android, the Editor's Multiplayer Play Mode is Unity 6-only, so two-client testing in the Editor needs ParrelSync, a desktop build plus the Editor, or a Node test client. |
| **Android scripting backend** | IL2CPP, ARM64 (existing) | `ProjectSettings.asset:267, 806-807` | Stripping (above). **INTERNET permission:** `ForceInternetPermission: 0`. I could not verify that Unity adds the permission automatically when the networking is done by NativeWebSocket's `System.Net.WebSockets`. Proposed: set "Internet Access = Require" in M3-C **[OWNER]** (a project-setting change). |
| **Transport** | WSS through Cloudflare | Cloudflare docs | Idle timeout and Cloudflare-side restarts mean the server must keep pinging and the client must reconnect (§11). |

---

## 5. Recommended architecture **[PROPOSED]**

```mermaid
flowchart LR
  subgraph Android["Unity client (Android, IL2CPP)"]
    Lobby["Lobby: 1 vs 1 card"] --> Conn["OnlineConnection\n(Colyseus SDK)"]
    Conn --> OMS["OnlineMatchSession : IMatchSession"]
    LMS["LocalMatchSession : IMatchSession\n(RondaGame + SimpleAi, unchanged)"]
    OMS --> GC["GameController / GameScreen\n(existing animation code)"]
    LMS --> GC
  end
  Conn -- "wss://ronda.tahableu.me\n(join, intents)" --> CF["Cloudflare edge\n(TLS)"]
  CF -- "Tunnel (outbound from VM)" --> CFD["cloudflared on OCI VM"]
  CFD -- "http://127.0.0.1:2567" --> SRV
  subgraph VM["OCI VM (existing)"]
    SRV["zellige-server (Node 24, Colyseus 0.18, 1 process)"]
    SRV --> Room["RondaRoom ×N\n(2 seats each)"]
    Room --> Dom["domain/ronda (TypeScript port)\nauthoritative rules"]
    SRV --> Health["GET /health"]
  end
```

**Responsibilities:**

| Area | Unity client | Colyseus server |
|---|---|---|
| Matchmaking | 1 vs 1 card → "Finding opponent…" → cancel | `joinOrCreate("ronda_1v1")`, 2 seats, room locked when full |
| Identity | Stores and sends a server-issued guest token | `onAuth` verifies the token. **The client never chooses its seat or player ID.** |
| Deck and deal | Never sees the deck | Cryptographically secure shuffle (`crypto.randomInt`), deal, dealer selection |
| Turn | Shows the turn; sends intents only | Owns `currentSeat`; refuses intents from the wrong seat |
| Moves | Sends `play_card {cardId}` and `announce {rank}` | Validates the payload (zod) and legality (own hand, turn, state); applies the rules |
| Captures and scoring | Animates the events it receives | Computes everything (capture, Missa, Derba, ronda/tringla, dealer +5, cards over 20, target 41) |
| End | Shows the result; records a local "online" history entry only from server data **[OWNER, D-O-13]** | Emits `MatchEnded`; disposes the room |
| Disconnect | Overlay "Reconnecting…"; auto-reconnect; manual rejoin after an app restart | `onDrop` → `allowReconnection(client, grace)`; then the policy decided in §17 |

**Unity integration principle [PROPOSED]:**
- The existing renderer consumes engine **events**. Online mode feeds `GameScreen` the **same event kinds**, produced by the server and redacted for each client.
- This is the `IMatchSession` seam already planned in `docs/product/03_lobby_implementation_plan.md` §2.5. `LocalMatchSession` wraps today's code, and Me vs Computer behaviour stays byte-identical (the golden master is unaffected).
- `GameScreen` needs a **seat-relative view**: the local player is always drawn at the bottom, whatever their server seat.

---

## 6. C# / TypeScript rules strategy

### 6.1 Options

| | A. Port to TypeScript + parity tests | B. Language-independent spec → generate or validate both | C1. .NET rules sidecar called by Node | C2. C# compiled to WebAssembly, loaded in Node | C3. Replace Colyseus with a .NET server |
|---|---|---|---|---|---|
| Complexity | Medium. About 950 lines including comments, plus about 80 for the AI; the code has no Unity dependencies and few C#-specific features. | High. A rules DSL or formal spec plus two code generators, or a spec plus hand-written implementations. | Medium-high. Inter-process protocol, lifecycle, two runtimes on the VM. | High. .NET WASI / NativeAOT-LLVM tooling for this is experimental (**[ASSUMPTION]**, not evaluated in depth). | Low for rules (reuse), but **contradicts the owner's Colyseus selection**. |
| Maintenance | Two implementations; every rule change lands twice. | A DSL to maintain; generated code is hard to debug. | Two deployables; versions must match. | A fragile build chain. | — |
| Testability | Excellent with shared vectors (§6.3). | Good, if the spec is executable. | Exact same engine. | Exact same engine. | — |
| Divergence risk | Medium → **Low** once the vectors cover the golden master and edge cases. | Low in theory; the generator is a new source of bugs. | None for rules; adds latency and failure modes. | None for rules; runtime risk. | None. |
| Fit for now | **Good.** The engine is small, deterministic and fully event-logged. | Poor. Rules are still moving (H-1…H-10, Catch, timing), so a DSL would freeze guesses. | Poor for a small team: doubles the operations work. | Poor: experimental tooling. | Rejected by the owner's decision. |
| 2v2 (later) | Needs a 4-seat generalisation in **both** engines. Vectors make it safe. | Same work. | Same work, once. | Same work, once. | — |

### 6.2 Recommendation **[PROPOSED] [OWNER OD-1]**

Choose **A plus a light form of B: an executable specification made of shared conformance vectors.**

- **The C# engine stays the reference implementation.** It already has 279 tests, including the golden master and the deterministic fixture.
- **The TypeScript port is a faithful translation** in `zellige-server/src/domain/ronda/`. Card IDs, event kinds and the canonical log format are identical to `EventLog.Canonical`.
- **Parity is proven by vectors produced from the C# engine** (§6.3), committed to the server repository and run in its CI.
- **Rejected:**
  - pure B: premature while the rules are unresolved;
  - C1/C2: operational or tooling risk without benefit at this size;
  - C3: contradicts the owner's selection.
- **Rule changes follow this order:** the docs (spec text) → C# change + tests → regenerated vectors → TypeScript change until the vectors pass. Online-only rules (timers, AFK, abandonment) live **only in the room layer**, never in the shared rules core, so local play is unaffected.

### 6.3 How parity is proven without touching the engine **[PROPOSED]**

1. **Deck orders can be rebuilt from the events.** **[IMPL]** Each deal moves the top `CardsPerDeal` cards to the first player, then to the other (`RondaGame.cs:282-284, 302-309`). `DealStartedEvent` carries both hands.
   - So the five `DealStarted` events of a deck round reproduce that deck's full 40-card order, given who plays first in each deal (H-1).
   - The first dealer is in `DeckStartedEvent`.
   - **Therefore the TypeScript engine never needs .NET's `System.Random`.** The vector supplies the deck order for each deck round.
2. **A vector** is a JSON file containing:
   - the rules configuration;
   - the first dealer;
   - the per-deck-round card orders;
   - the ordered **commands** (`play seat cardId`, `announce seat rank`);
   - the expected **canonical event lines**;
   - the final scores and winner.
3. **Producing vectors** needs a small **test-only exporter** in the Unity repository (an EditMode test or Editor menu). It replays the 40 golden-master matches and the `FromSetup` scenarios and writes JSON. This is **a new file in the Unity repo**, so it needs approval in M3-B **[OWNER OD-10]**.
   - It changes no engine code, and the golden-master fingerprints stay unchanged.
   - It also needs to log the commands, which the golden-master harness already issues (`GoldenMasterTests.cs:78-94`).
4. **The TypeScript engine API** takes the deck orders through an injectable `DeckSource`:
   - server: secure shuffle;
   - tests: orders from a vector.
5. **What the vectors cover:**
   - the 40 golden-master matches (21,285 events);
   - every `RulesTests`, `EndOfDeckTests`, `RulesSettingsTests` and `StateFactoryTests` scenario that can be expressed as a vector;
   - every H-1…H-10 option (both values);
   - the F-1 characterisation.
6. **The AI** (only if the autopilot is approved, D-O-02) needs its own vectors. It uses `System.Random` for tie-breaks (`SimpleAi.cs:45`), so either port .NET's seeded algorithm or record its choices. Not needed for M3-B.

---

## 7. Server state visibility model **[PROPOSED]**

| Tier | Contents | Mechanism |
|---|---|---|
| **Public** (both players) | Match status (waiting / active / finished / abandoned), seat display names, both scores, current seat, dealer, deck round, deal number, stock count, **table cards**, **hand sizes**, pile sizes, announcement window open/closed, **resolved** announcements, last play (seat, card, drop or capture: needed for Derba), connection status per seat, rules version, match ID | Untagged Schema fields (`RondaState`) |
| **Private** (owner only) | That player's hand (card IDs); their own **sealed** announcements, before resolution | `PlayerPrivate` schema with `@view()` fields. `client.view.add(players[seat].private)` only for that seat's client, in `onJoin` and `onReconnect`. |
| **Server-only** | Remaining deck order; the opponent's hand from each player's point of view; sealed announcements from the opponent's point of view; the random-number state; pending timers; reconnection tokens; auth data | Plain TypeScript fields on the room or domain object, **never on the Schema state** |

**Event stream [PROPOSED]:**
- The domain emits the same events as C#. Before sending, the room **redacts them for each client**: `DealStarted` carries only the recipient's own hand; the opponent's hand appears as a count.
- Each event gets a per-room increasing `seq`. Events are sent with `client.send("events", {fromSeq, events})`.
- The Schema state remains the **source of truth for resync and reconnection**. Events exist so the client can animate, not as the only record.

**Why both, and the alternative rejected:**
- **State only:** loses "what just happened" (which cards a play captured, why points were awarded), which `GameScreen` needs to animate.
- **Events only:** makes reconnection and late resync fragile.

**Leak prevention controls [PROPOSED]:**
- **Nothing hidden goes into untagged Schema fields.** A unit test walks the Schema definition and fails if a hand or deck field lacks a view tag.
- **Integration test:** client B's decoded state and received messages never contain any card ID from A's hand (§13.2).
- **Redaction lives in one function** (`redactFor(seat, event)`), covered by tests for every event type.
- **Do not log the full state to the client in development builds.** Keep `@colyseus/monitor` / playground off in production, or behind authentication **[ASSUMPTION]**: verify their access controls in M3-B.
- **StateView caveat** **[FACT]**: "not yet optimized for large datasets". Our data is tiny (≤ 40 card IDs per room), so this does not apply.
- **Fallback if StateView proves awkward with the C# SDK:** send the private hand with `client.send("hand", …)`. Keep it as an option.

---

## 8. Message protocol proposal **[PROPOSED]**

**Sender identity is always taken from the server's `client` object** (`client.sessionId` → seat mapping, `client.auth`). Payloads never contain a seat, player ID, score or state. Every handler is wrapped in `validate(zodSchema, …)`: a malformed payload disconnects the client with code 4002 **[FACT]**.

Every client intent carries `seq` (a per-client increasing integer). The server keeps `lastSeq` per seat: a duplicate or old `seq` is **acknowledged without being applied**. This makes retries after a reconnect safe.

### 8.1 Client → server

| Message | Payload | Validation | Server response | Changes state |
|---|---|---|---|---|
| *(join)* `joinOrCreate("ronda_1v1", {protocolVersion, displayName})` | options | `onAuth`: valid guest token; `protocolVersion` equals the server's (else refused with a "please update" code); display name sanitised server-side (length, charset) | Seat assigned; state sync; `welcome {seat, matchId, rulesVersion}` | Yes (seat) |
| `ready` | `{seq}` | Sender is seated; match in "waiting" | When both are ready (or immediately, if the owner prefers auto-start **[OWNER]**): server deals, then `events` | Yes |
| `play_card` | `{seq, cardId: int 0..39}` | Status active; sender's seat is the current seat; card is in the sender's **server-side** hand; legal under `MustCapture`; not mid-resolution | `events` to both (redacted), or `action_rejected {seq, code}` | Yes |
| `announce` | `{seq, rank: 1..7 or 10..12}` | Window open; the sender holds ≥2 of that rank; rank not played this deal; not already announced (same rules as `GetAnnounceableRanks`) | `ack {seq}`. The announcement stays **sealed**: the opponent gets nothing until resolution. | Yes (private) |
| `leave` | — (`room.leave()`, a consented leave) | — | `onLeave`; abandonment policy **[OWNER OD-5]** | Yes |
| `ping` (optional) | — | Rate limited | `pong`. Colyseus already does WebSocket keep-alive (**[ASSUMPTION]**: confirm the interval against Cloudflare's idle timeout in S-3). | No |

**Not accepted, ever:** a score, deck, hand, seat, turn, capture list, match result or timestamp from the client. The client's clock is never used: all timers run on `this.clock`.

### 8.2 Server → client

| Message | Payload | Notes |
|---|---|---|
| `welcome` | `{seat, matchId, rulesVersion, protocolVersion}` | Sent after the join. The client turns seats into "you / opponent" with it. |
| `events` | `{fromSeq, events: [...]}` | Redacted per client. Event kinds mirror `GameEvents.cs`. |
| `action_rejected` | `{seq, code: NOT_YOUR_TURN \| CARD_NOT_IN_HAND \| ILLEGAL_PLAY \| WINDOW_CLOSED \| MATCH_NOT_ACTIVE \| RATE_LIMITED}` | Codes are text keys for localisation (D8). |
| `ack` | `{seq}` | For announcements and duplicate `seq` values. |
| `opponent_connection` | `{status: connected \| reconnecting \| left, graceEndsAt?}` | Also mirrored in the public state. |
| `match_finished` | `{winnerSeat, scores[2], reason: normal \| opponent_left \| abandoned \| server_shutdown}` | The client records its local "online" history only from this message **[OWNER, D-O-13]**. |

**Request/response** (`room.request()`, Colyseus 0.18) could replace `seq`/`ack` for `play_card`. It is worth evaluating in M3-B, but `seq` also covers queued resends after a reconnect (`MaxEnqueuedMessages` **[FACT]**).

### 8.3 Match lifecycle

```mermaid
stateDiagram-v2
  [*] --> Waiting: onCreate (1st player seated)
  Waiting --> Disposed: last player leaves / seat reservation expires
  Waiting --> Ready: 2nd player seated (room auto-locks)
  Ready --> Active: both ready → server shuffles and deals
  Active --> Active: play_card / announce / server timers
  Active --> Suspended: a player drops (onDrop → allowReconnection)
  Suspended --> Active: onReconnect (state resync + view re-added)
  Suspended --> Abandoned: grace expires / consented leave [OWNER OD-5]
  Active --> Abandoned: consented leave [OWNER OD-5]
  Active --> Finished: engine MatchEnded
  Finished --> Disposed: clients leave / short timeout
  Abandoned --> Disposed
  Active --> Abandoned: server shutdown (in-memory state lost) [OWNER OD-12]
```

- **Room ownership:** the room itself. There is no "host player"; no client can change room settings.
- **Seats:** assigned in join order (0, 1). The first dealer is random, so seat order gives no advantage.
- **Duplicate join requests:** client-side, the button is disabled while connecting. Server-side, a per-process map from player ID to room ID refuses or redirects a second active seat for the same identity (works with one process; would move to presence with Redis later).
- **Timeouts:** seat reservation is 15 s by default **[FACT]**. A waiting-room timeout ("no opponent found") and turn and announcement timers depend on **[OWNER OD-4]**. All use `this.clock`.

---

## 9. Matchmaking and identity

**Minimum first experience [PROPOSED]:**
- **Random matchmaking:** `joinOrCreate` on one room type; room capacity 2; rooms not publicly listed.
- **"Finding opponent…"** with a Cancel button that leaves the room.
- **No** private codes, friends, ranking or rating in the first prototype. Private rooms with a code (D-O-06) are a small addition later using `create` and `joinById` **[OWNER OD-15]**.

**Identity options:**

| | Device-generated ID | **Server-issued signed guest token** **[PROPOSED]** | Accounts (email/OAuth; `@colyseus/auth` has OAuth support **[ASSUMPTION]**: verify) |
|---|---|---|---|
| Recognition | Weak: anyone can claim any ID | The server creates the guest ID and signs it (HMAC/JWT); the client stores the token | Strong |
| Reconnect after app restart | Possible | Possible: token plus cached reconnection token | Possible |
| Device change or reinstall | Lost | Lost (unless linked later) | Kept |
| Match history and stats | Not trustworthy | Server-side history per guest, if persisted | Yes |
| Ranking | Unsafe | Unsafe (unlimited new guests) | Required |
| Abuse prevention | None | Rate limit token issuance per IP; ban per guest ID (weak) | Better |
| Cost and complexity | Trivial | Small: one HTTP route plus a signing secret on the server | Larger (providers, privacy, data deletion, D-O-14) |

- **Recommendation:** server-issued signed guest tokens for M3-E, behind an `identity/` boundary so accounts can be added later. M3-B/C/D can run with anonymous sessions on a development server.
- **The local profile is not an identity.** Only its display name (and avatar ID) may be sent as **untrusted cosmetic** data, re-validated by the server **[OWNER OD-6]**.
- **Package change:** the package changed to `com.pyramidStudio.Zellige` (§2.1), and stored tokens live in the app's local data. Changing the package again would lose guest identities.

---

## 10. OCI deployment design

### 10.1 Target **[PROPOSED]**

`Unity (wss://ronda.tahableu.me)` → Cloudflare edge (TLS) → **Cloudflare Tunnel** → `cloudflared` on the VM → `http://127.0.0.1:2567` (Colyseus).

**Why the Tunnel is preferred:**
- no inbound OCI port or security-list change;
- TLS is handled at the edge (no certificate on the VM);
- WebSockets are supported **[FACT]**;
- the owner already uses it.

**Rejected alternative:** Nginx/OpenResty on 443 with Let's Encrypt or a Cloudflare origin certificate. It is viable ([Colyseus Nginx guidance](https://docs.colyseus.io/deployment) **[FACT]**), but needs ingress port changes and certificate management. Use it only if no Tunnel exists.

### 10.2 Requirements

| Item | Proposal |
|---|---|
| Runtime | Node 24 LTS for the VM's architecture **[OWNER OD-7]** |
| Process | **Follow the VM's existing convention [OWNER OD-8].** If Docker is used: an image from a Node 24 base, `restart: unless-stopped`, port bound to `127.0.0.1` only. Otherwise: a **systemd** unit or PM2 in **fork** mode (never cluster **[FACT]**). Run as a dedicated non-root user. |
| Build | `tsc` → `node build/index.js`; `NODE_ENV=production`; never `tsx`/`ts-node` in production **[FACT]** |
| Routing | A new Tunnel public hostname `ronda.tahableu.me` → `http://localhost:2567`. **Adding** a hostname rule does not change existing rules, but in a locally managed `config.yml` it must go **above** the catch-all rule **[ASSUMPTION]**: confirm against the owner's config. |
| Health | `GET /health` → 200 with version and room count, reachable through the Tunnel for uptime checks |
| Logs | Structured JSON to stdout → journald or Docker logs, with rotation. Never log tokens; log match IDs, seats and error codes. |
| Restart | Automatic restart on crash. **A restart ends every active match** (in-memory rooms). Policy **[OWNER OD-12]**. |
| Graceful shutdown | SIGTERM → `onBeforeShutdown` broadcasts "server updating", then rooms are disposed; clients get 4001 **[FACT]**. Deploy only when the room count is 0, or accept the abandonments. |
| Firewall | Nothing inbound needed with the Tunnel; outbound 443 for `cloudflared` (already in place if it runs) |
| Resources | Measure (§12). The process is small; the VM's headroom is unknown. |
| Backup | v1 is stateless apart from the signing secret and config. Back up those; matches are not persisted. |

### 10.3 Scaling

- **One process, default in-memory presence and driver.** That is sufficient until a single process is measurably saturated.
- **Redis presence and driver are required only for multiple processes or machines** **[FACT]**.
- A per-identity "already in a room" check (§8.3) also moves to presence at that point.
- No database until online history, ratings or accounts are approved (D-O-13, D-O-03).

### 10.4 Missing infrastructure facts, and how to provide them safely

I did **not** connect to the VM (no authorised read-only access was configured) and did not read any credentials. The owner can run these **read-only** commands and paste the output **after removing secrets**:

| Needed | Read-only command (on the VM) | Redact |
|---|---|---|
| CPU architecture, OS | `uname -m; cat /etc/os-release` | — |
| Size and headroom | `nproc; free -h; df -h /` and `uptime` | — |
| What runs now | `docker ps --format '{{.Names}}\t{{.Image}}\t{{.Ports}}'` and `systemctl list-units --type=service --state=running` | — |
| Ports in use | `sudo ss -tlnp` | — |
| Tunnel present and mode | `cloudflared --version`; `systemctl status cloudflared` (look for `--token` vs `--config`) | **The token value**, if shown |
| Ingress rules (if locally managed) | `sudo cat /etc/cloudflared/config.yml` (or `~/.cloudflared/config.yml`) | The `credentials-file` path is fine; never paste the JSON credentials file |
| Reverse proxy in use | `nginx -v` / `openresty -v`; list of `server_name`s | Certificate paths only |
| Node present | `node -v` (may be absent) | — |
| DNS and zone | Cloudflare dashboard: is `tahableu.me` a Cloudflare zone? Is "WebSockets" on (Network settings)? Is the Tunnel remotely managed (dashboard) or local? | — |
| OCI | Shape (e.g. VM.Standard.A1.Flex or E-series), Always Free or paid, region | — |

---

## 11. Security and reliability

| Threat | Server control (authoritative) | Client control (UX only) |
|---|---|---|
| Forged actions / another player's identity | Seat comes from `client.sessionId`; `onAuth` token check; payload carries no identity | — |
| Out-of-turn move | `seat == currentSeat` check | Disable cards when it is not your turn |
| Card not in hand | Check against the server-side hand | Only show own cards |
| Duplicate or replayed message | Per-seat `seq` (§8); state checks; the WebSocket session is bound to the room | Disable the card after tapping it |
| Manipulated client clock | All timing on `this.clock`; the client sends no timestamps | — |
| Hidden-hand leakage | StateView tiers; redaction function; leak tests (§7, §13) | — |
| Room ID guessing | Rooms unlisted; `joinById` refused for `ronda_1v1` unless private codes are approved; full rooms are locked **[FACT]** | — |
| Reconnect to the wrong room | Reconnection token is room-bound **[FACT]**; identity in `client.auth` checked again in `onReconnect` | Discard the cached token when the match ends |
| Server restart mid-match | State lost (in-memory): broadcast and abandonment policy **[OWNER OD-12]**; deploy at 0 rooms | "Server updating" message |
| Malformed payloads | zod `validate()` → disconnect 4002 **[FACT]** | — |
| Excessive requests | Per-client rate limit (e.g. N messages per second, value to be measured); `onAuth` rate limit per IP; Cloudflare in front | Debounce input |
| Unexpected disconnect | `onDrop` → `allowReconnection(grace)`; policy **[OWNER OD-5]** | Reconnecting overlay; SDK auto-reconnect |
| Cloudflare idle closure or Cloudflare-side restart | Keep-alive within the idle timeout; tolerate drops | Auto-reconnect (MaxRetries 15 **[FACT]**) |
| Android app sent to the background | Same as a drop | On resume: SDK reconnect, or manual `Reconnect<T>(token)` |
| Version skew | `protocolVersion` refused in `onAuth`; schema mismatch is detected by the SDK **[FACT]** | "Please update" message |

**Latency:**
- A turn-based game has no real-time needs. Human think time dominates, and a 100–300 ms round trip is invisible next to the 0.7–1.4 s pacing used offline (`GameController` `aiMinDelay`/`aiMaxDelay`).
- **[PROPOSED]** Keep the default `patchRate` or lower it. Use no simulation loop (`setTimestep`), no client prediction and no lag compensation.

---

## 12. Cost and capacity

| Item | Cost | Label |
|---|---|---|
| Colyseus framework (`colyseus`, `@colyseus/*`) | Free, MIT | **[FACT]** |
| Colyseus Unity SDK | Free, MIT. It bundles GameDevWare.Serialization and NativeWebSocket, **whose licences must be checked** before release. | **[FACT]** / **[ASSUMPTION]** for the bundled licences |
| Node.js | Free | **[FACT]** |
| OCI VM | Existing. Marginal cost is likely zero **if** it is an Always Free shape with headroom: **unverified** (§10.4) | **[ASSUMPTION]** |
| Bandwidth | Small: a match exchanges a few hundred small messages. Measure in M3-F. | **[ASSUMPTION]** |
| Domain and DNS | Existing domain; Cloudflare DNS and Tunnel are free plan features | **[ASSUMPTION]** (plan not checked) |
| TLS | Free (Cloudflare edge certificate) | **[ASSUMPTION]** |
| Monitoring | Optional: a free external uptime check on `/health`; the logs already exist | **[PROPOSED]** |
| Colyseus Cloud (managed) | Paid; **not recommended** (self-hosting was chosen) | — |
| Redis / database | **Not needed** for v1 | **[PROPOSED]** |

**Capacity:** I have **no measured numbers**, and none are invented here.

**Measurement plan (M3-F):**
1. Idle process RSS memory on the VM.
2. RSS growth per active room, measured with a headless Node client script holding *n* complete simulated matches (the `@colyseus/testing` / SDK clients).
3. CPU per action under load.
4. Event-loop lag (p99).
5. Open WebSockets through `cloudflared`.

**Safe concurrent matches** is then about min((RAM headroom − safety margin) ÷ RSS per room, CPU limit at a target p99 event-loop lag), checked against the VM's real headroom and the needs of the existing services.

---

## 13. Testing strategy (designed now; implemented from M3-B)

### 13.1 Rules parity

| Check | How |
|---|---|
| Same start, same action, same table, captures, scores, end-of-deck and match result | **Vectors from C#** (§6.3), replayed by the TypeScript engine; compare the **canonical event lines** one by one and the final fingerprint (FNV-1a, same algorithm) |
| Coverage | The 40 golden-master matches; every RL/ED/ME/H-x scenario expressible as commands; both values of every H-1…H-10 option; F-1 |
| Drift guard | Server CI fails if any vector fails. The Unity repo's golden-master fingerprints stay unchanged. Vectors are regenerated only through the exporter, never edited by hand. |
| Version link | Every vector file records the Unity commit and `RondaGame.cs` hash it came from |

### 13.2 Multiplayer integration (server repo, `@colyseus/testing`, Vitest **[PROPOSED]**)

1. Two clients join → one room, two seats, status active after both are ready.
2. Both decode the same public state (table, scores, turn, stock count).
3. **Leak test:** after every deal and every event, B's decoded state and messages contain **no** card ID from A's hand or from the stock, and the reverse.
4. Playing out of turn → `NOT_YOUR_TURN`, state unchanged.
5. Playing a card the player does not own → `CARD_NOT_IN_HAND`, state unchanged.
6. The same `seq` sent twice → applied once.
7. A full match played by scripted clients from a vector deck (deterministic `DeckSource`): both clients agree on the final score, and it equals the vector.
8. Drop and reconnect inside the grace period → same seat, same hand, state matches; outside the grace period → the policy outcome.
9. Graceful shutdown → clients get 4001; the match is reported as abandoned per the policy.
10. Malformed payload → disconnect 4002.
11. Wrong `protocolVersion` → refused at join.

### 13.3 Unity side

- **EditMode:**
  - `IMatchSession` contract tests: local and online sessions emit the same event kinds;
  - seat-relative mapping (local player is seat 0 or seat 1);
  - redacted `DealStarted` handling;
  - the reconnecting overlay state machine.
- **Play Mode:** online flow against a **local Node server** started by the test script or manually (CI later); a Unity client plus a Node scripted opponent.
- **Two Android devices (M3-F):** two real phones on different networks (Wi-Fi and mobile data) against `wss://ronda.tahableu.me`. Checklist:
  - a full match;
  - Back → Leave flow;
  - app sent to the background for 10 s and for longer than the grace period;
  - airplane-mode toggle;
  - server redeploy during a match.

  Results are reported as **device tests**, separate from Editor results.
- **Regression:** all existing tests stay green (279 EditMode + 10 Play Mode as of L2), and the golden master is unchanged.

---

## 14. Proposed `zellige-server` repository (not created) **[PROPOSED]**

```
zellige-server/
├─ package.json              # node >= 24 engines; exact pinned colyseus 0.18.x, @colyseus/schema 5.x, zod
├─ package-lock.json
├─ tsconfig.json             # strict; outDir build/
├─ .nvmrc                    # 24
├─ src/
│  ├─ index.ts               # boot: listen, /health, shutdown hooks
│  ├─ app.config.ts          # Colyseus config: rooms, transport, express routes
│  ├─ rooms/
│  │  ├─ RondaRoom.ts        # lifecycle, seats, timers, message handlers (thin)
│  │  └─ redaction.ts        # redactFor(seat, event)
│  ├─ schema/                # @colyseus/schema state classes (public + @view private)
│  │  ├─ RondaState.ts
│  │  └─ PlayerState.ts
│  ├─ protocol/              # message names, zod payload schemas, error codes, PROTOCOL_VERSION
│  │  └─ messages.ts
│  ├─ domain/ronda/          # pure TS port of Zellige.Core: no Colyseus imports
│  │  ├─ cards.ts  captureRules.ts  rulesConfig.ts  events.ts  rondaGame.ts  deckSource.ts
│  │  └─ eventLog.ts         # canonical lines + FNV-1a, identical to the C# EventLog
│  ├─ matchmaking/           # duplicate-seat guard, (later) private codes
│  └─ identity/              # guest token issue/verify; the only place that knows the secret
├─ test/
│  ├─ domain/                # vector replay, unit tests
│  ├─ rooms/                 # @colyseus/testing integration + leak tests
│  └─ vectors/               # JSON generated by the Unity-repo exporter (read-only here)
├─ infra/
│  ├─ Dockerfile | zellige-server.service   # whichever matches the VM convention
│  └─ cloudflared-ingress.example.yml       # documentation only, no credentials
└─ docs/
   ├─ README.md  PROTOCOL.md  DEPLOY.md  RUNBOOK.md  CHANGELOG.md
```

**Deliberately absent:** microservices, a message broker, a database, Redis, a monorepo.

**Coordinating with the Unity repository:**
1. **Schema → C#:** generated with `npx schema-codegen src/schema/* --csharp --output <unity>/Assets/Zellige/Scripts/Online/Generated/` **[FACT for the command form]**. The generated files are committed in the Unity repo, with a header naming the server commit.
2. **`PROTOCOL_VERSION`:** an integer in `protocol/messages.ts`, mirrored as a C# constant. Bumped on any breaking message or schema change; old clients are refused politely.
3. **`docs/PROTOCOL.md`:** the human-readable contract, versioned with a changelog.
4. **Vectors:** flow one way, Unity exporter → server `test/vectors/`, each with its source commit recorded.
5. **Releases:** a server change that breaks the protocol is deployed **before** the matching client build, or both versions are accepted for a transition period **[OWNER]**.

---

## 15. Roadmap with acceptance criteria **[PROPOSED]**

| Stage | Content | Depends on | Acceptance criteria |
|---|---|---|---|
| **M3-B Server foundation** | Create the repo; TypeScript domain port; DeckSource; canonical log; Unity-repo **vector exporter** (test-only); room skeleton (join, 2 seats, waiting → active, deal from DeckSource); `/health`; CI (lint, build, tests). **Spike S-1:** run the server locally. | OD-1, OD-2, OD-3, OD-7, OD-9, OD-10 | 100 % of the vectors pass (40 golden matches + scenarios + H-options); integration tests 1, 2, 4, 5, 10, 11; **no Unity runtime change**; Unity suite unchanged and green |
| **M3-C Unity connection** | Add the SDK (pinned commit); `link.xml` if needed; Internet permission; connection screen from the 1 vs 1 card (development flag); join, show seat and opponent connected. **Spike S-2:** an IL2CPP ARM64 APK on a real device connects to a LAN server and decodes state; callbacks on the main thread. | M3-B, OD-10 | The device connects, joins and receives state with no stripping errors; Me vs Computer unchanged (golden master, Play Mode suite); the offline flow works in airplane mode |
| **M3-D Authoritative gameplay** | `IMatchSession` seam; `OnlineMatchSession`; seat-relative `GameScreen`; event stream with `seq`; private hand via StateView; announce and play intents; result screen | M3-C, OD-2, OD-3 | Two clients (Editor + Node bot, then two devices on LAN) finish a match; leak tests pass; both clients show the same final score; Unity local mode byte-identical |
| **M3-E Matchmaking, identity, disconnects** | Guest tokens; duplicate-seat guard; finding-opponent UI and cancel; `onDrop`/`allowReconnection`; reconnect overlay; manual reconnect after an app restart; timers per decisions; abandonment outcome | M3-D, OD-4, OD-5, OD-6, OD-12 | Integration tests 6, 8, 9 pass; scripted drop and reconnect within and beyond the grace period; no stuck rooms (rooms disposed in every path) |
| **M3-F Deployment + Android full-match testing** | Deploy behind `wss://ronda.tahableu.me` (after the owner provides §10.4 facts and approves the deploy); **Spike S-3:** WebSocket via the Tunnel + keep-alive vs idle timeout; capacity measurements (§12); runbook; two-device test checklist | M3-E, OD-8, OD-11 | Two phones on different networks complete five matches; the background, airplane and redeploy cases behave as the policy says; `/health` monitored; measured RSS and CPU per room recorded; existing VM services unaffected (owner verifies) |
| Later | Private rooms with codes, online history/stats (server-owned), ranked, **2v2** (4-seat engine generalisation in **both** engines + new vectors, D-O-10) | Owner approvals | — |

---

## 16. Risks and unresolved gameplay rules

### 16.1 Rules uncertainties and their online impact

| Item | Current behaviour (offline) | Online impact | Classification |
|---|---|---|---|
| **R-1 Announcement window** (M-31/M-32, U-3) | Closes after 2 plays (`AnnounceWindowPlays = 2`); sealed, then resolved | Works online unchanged (deterministic, no timer). The reference game uses about 15 s *timed* windows. | **Blocks M3-D's design** → **[OWNER OD-2]**: keep the play-count window (recommended for v1, keeps parity) or design a timed window |
| **R-2 Turn timer / AFK** (D-O-09, D-O-02) | None (Nadia never stalls; the human may wait forever) | An idle player would block the room forever | **Blocks M3-E** → **[OWNER OD-4]** (timeout length, then autopilot / auto-play / forfeit) |
| **R-3 Abandonment and disconnect result** (D6 local, D-O-08) | Local abandon = no result | Who wins when a player leaves or times out? | **Blocks M3-E** → **[OWNER OD-5]** |
| **R-4 Catch** (`mvp/05`; UK-1/2/4/9 unknown) | Not implemented | Hidden pairs carry no penalty online either | **Outside the first 1v1 prototype**; same as offline **[OWNER confirms in OD-3]** |
| **R-5 F-1** (both reach 41 in a tally, exact tie → the next deck ends at its first point) | Pinned by a characterisation test | Rare; must behave the same online | **Isolated by parity** (vectors include it); a rule decision later (M-50) |
| **R-6 H-1…H-10** | Defaults = MVP behaviour | The same defaults online, frozen as `rulesVersion = 1` | **Isolated behind configuration**; every option covered by vectors |
| **R-7 U-1 MustCapture** | Free choice (`MustCapture = false`) | Affects every turn | Configuration; the same default online |
| **R-8 Human announces all pairs at once** (UI) | One button announces every eligible rank | The protocol allows per-rank announcements; the client may keep "announce all" | Client UX choice; no rule change |
| **R-9 Ronda credit timing** (C-2) | Credited at resolution | Same | Isolated; same as offline |

### 16.2 Technical risks

| # | Risk | Likelihood / impact | Mitigation |
|--:|---|---|---|
| T-1 | The TypeScript port diverges from C# | M / H | Vectors in CI (§6.3); C# is the reference; port line by line |
| T-2 | Unity SDK + IL2CPP stripping + ARM64 problems | M / H | Spike S-2 early in M3-C; pin the commit; `link.xml` |
| T-3 | Hidden information leaks through state or logs | L / H | Tiered model, redaction function, leak tests |
| T-4 | Cloudflare idle or edge restarts drop sockets | M / M | Keep-alive; SDK auto-reconnect; `allowReconnection` |
| T-5 | Server restart loses active matches | M / M | Deploy at 0 rooms; graceful notice; explicit policy |
| T-6 | Colyseus minor-version churn (0.18 → 0.19) breaks the client | M / M | Pin exact versions; upgrade server and SDK together behind `PROTOCOL_VERSION` |
| T-7 | The shared VM is affected (CPU, RAM, ports) | L / H | Bind to 127.0.0.1; measure; memory limit (Docker `--memory` or systemd `MemoryMax`) **[OWNER OD-8]** |
| T-8 | `GameController` refactor breaks local play | M / H | `IMatchSession` seam with the local session wrapping the existing code; golden master + 279 + 10 tests |
| T-9 | Identity spoofing with device IDs | H (if chosen) / M | Server-issued tokens (§9) |
| T-10 | Package/app identity changes orphan tokens | L / M | Settle package ID and display name before M3-E (I-7) |

---

## 17. Owner decisions required

### Before M3-B

| # | Decision | Recommendation |
|--:|---|---|
| **OD-1** | Rules strategy | TypeScript port + C#-generated conformance vectors; C# stays the reference (§6) |
| **OD-2** | Online announcement window | Keep the offline play-count window (`AnnounceWindowPlays = 2`) for v1 |
| **OD-3** | Online rules v1 | Exactly today's `RulesConfig` defaults (H-1…H-10, F-1 behaviour, `MustCapture = false`); **no Catch** in 1v1 v1 |
| **OD-7** | Node version and pinning | Node 24 LTS; Colyseus 0.18.x and schema 5.x pinned exactly |
| **OD-9** | Server repo | Name `zellige-server`, private, licence, CI provider (e.g. GitHub Actions), branch rules. The owner creates it. |
| **OD-10** | Unity-repo changes allowed per stage | M3-B: a test-only vector exporter. M3-C: Colyseus SDK package, `link.xml`, Internet permission. M3-D: the `IMatchSession` refactor of `GameController`/`GameScreen`. |

### Before M3-E

| # | Decision | Recommendation |
|--:|---|---|
| **OD-4** | Turn timeout and AFK handling (D-O-09, D-O-02) | Needs a playtest. Options: timeout → auto-play by `SimpleAi` port; timeout → forfeit after N timeouts; no timer + inactivity forfeit. |
| **OD-5** | Disconnect grace period and abandonment outcome | Grace 60 s (D-S-09 proposal). On expiry or a consented leave, the remaining player wins and the match counts as "opponent left". Confirm or choose. |
| **OD-6** | Identity | Server-issued signed guest token; local display name sent as untrusted cosmetic data; accounts later |
| **OD-12** | Server restart during a match | Deploy only at 0 rooms; otherwise abandon with notice (no persistence in v1) |
| **OD-15** | Private room codes in the first 1v1 release | Random matchmaking only first; codes next |

### Before M3-F

| # | Decision | Recommendation |
|--:|---|---|
| **OD-8** | Hosting mechanics | Existing Cloudflare Tunnel hostname; Docker or systemd to match the VM; memory limit. Needs the §10.4 facts first. |
| **OD-11** | Online results persistence and privacy (D-O-13, D-O-14) | None stored server-side in v1 beyond logs; the client keeps a local "online" history from `match_finished` only |
| **OD-13** | Package ID / display name settled (I-7) | Settle once before any online identity is issued |

---

## Sources

**Colyseus:**
- [Docs home (0.18)](https://docs.colyseus.io/getting-started)
- [Server scaffold](https://docs.colyseus.io/getting-started/server)
- [Unity SDK](https://docs.colyseus.io/getting-started/unity)
- [Room](https://docs.colyseus.io/room)
- [Room lifecycle](https://docs.colyseus.io/room/lifecycle)
- [Reconnection](https://docs.colyseus.io/room/reconnection)
- [SDK connection lifecycle](https://docs.colyseus.io/sdk/connection)
- [State View](https://docs.colyseus.io/state/view)
- [Deployment](https://docs.colyseus.io/deployment)
- [Scalability](https://docs.colyseus.io/scalability)
- [Unit testing](https://docs.colyseus.io/tools/unit-testing)
- [colyseus/colyseus releases](https://github.com/colyseus/colyseus/releases)
- [colyseus/colyseus-unity-sdk](https://github.com/colyseus/colyseus-unity-sdk) (`upm` branch `package.json`, `CHANGELOG.md`, `LICENSE`)

**Versions:**
- npm registry (`colyseus`, `@colyseus/core`, `@colyseus/schema`, `@colyseus/testing`, `@colyseus/sdk`), queried 2026-11-19
- [Node.js release schedule](https://raw.githubusercontent.com/nodejs/Release/main/schedule.json)
- [nodejs.org/dist/index.json](https://nodejs.org/dist/index.json)

**Cloudflare:**
- [WebSockets](https://developers.cloudflare.com/network/websockets/)
- [Tunnel FAQ](https://developers.cloudflare.com/argo-tunnel/faq/)
- [Tunnel routing](https://developers.cloudflare.com/tunnel/concepts/routing/)

**Repository:** files cited inline with paths and line numbers (HEAD `a8daa4d`).
