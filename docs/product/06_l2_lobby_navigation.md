# Product 06 — L2: Lobby Scene and Navigation

**Status:** IMPLEMENTED, awaiting owner review · **Date:** 2026-11-19 · **Committed by the owner in** `a8daa4d`
**Approvals applied:** D1–D10 (L2 brief). **Open owner questions honoured:** none of questions 1–4 is answered by the code (§7).

---

## 1. Scenes

| Build index | Scene | How it is made |
|--:|---|---|
| 0 (startup) | `Assets/Zellige/Scenes/Lobby.unity` | **Zellige > Build or Refresh Lobby UI** (`Editor/LobbyUiBuilder.cs`). Idempotent; it also writes the Build Settings order. |
| 1 | `Assets/Zellige/Scenes/Game.unity` | The existing scene. **Zellige > Add Lobby Navigation to Game UI** added only the new objects, so hand edits and object IDs were kept. |

- **Loading:** one scene at a time, with `SceneManager.LoadScene(name, Single)` (`App/SceneNavigator.cs`).
  - Taps are ignored while a load is in progress.
  - There is no bootstrap scene, no additive loading and no `DontDestroyOnLoad`.
- **Lobby contents:**
  - **Visuals:** a navy background with the table art's zellige border, the title "ZELLIGE · Moroccan Ronda", and three mode cards (D2).
  - **Mode cards:** **Me vs Computer** has **PLAY**. **1 vs 1** and **2 vs 2** show a locked **Coming Soon** button: it cannot be pressed and no action is wired to it (D1).
  - **Supporting objects:** the existing quit dialog, one Back router, one EventSystem and one camera.
  - **No placeholder buttons** for Profile, Statistics, Settings, How to play or About. Those come in L3/L4, and a button that does nothing would mislead.
- **Layout:** the same Canvas Scaler as the match (1920×1080, Expand). It was checked at 1920×1080, 2400×1080 and 1440×1080 with Editor renders, not on a device.

## 2. Match hand-off and lifecycle

| Step | Code | Behaviour |
|---|---|---|
| Me vs Computer tapped | `LobbyScreen.RequestMode` → `SceneNavigator.StartMatch` | Creates a fresh `MatchConfig`, stores it in `MatchHandoff`, loads Game. Locked modes return false and create nothing. |
| Game starts | `GameController.Start` → `MatchLifecycle.StartNew` | Takes the hand-off **once**. With no hand-off (Game opened directly, or Play Again) it uses a fresh Me vs Computer config, which is the previous behaviour. |
| Engine returns events | `GameController.PlayEvents` → `MatchLifecycle.Observe` | Runs **before** the animations. `MatchEndedEvent` (winner, scores) and the last `DeckStartedEvent` round become the completed record via `LocalDataStore.CompleteMatch`, exactly once. |
| Result → **Lobby** | `GameScreen.LobbyClicked` → `SceneNavigator.OpenLobby` | Records nothing; the result was saved when the engine ended the match. |
| Result → **Play Again** | Existing `NewGameClicked` → `StartNewMatch` | New session with a new match ID. |
| Leave confirmed | `ConfirmDialog.Confirmed` → `MatchLifecycle.Leave` → Lobby | The session becomes **Abandoned** (`AbandonMatch`). It is never completed and never a defeat. |

- **Final states:** `MatchSession` cannot move from Completed to Abandoned, from Abandoned to Completed, or record twice.
- **Engine and AI:** not modified.

## 3. Android Back

- **One listener per scene:** `UI/BackButtonRouter.cs`. Dialogs no longer read the key.
  - `QuitDialog.Update` was removed; a test checks that no dialog has an `Update` method.
  - If two routers were ever enabled together, only the newest responds.

| Where | Back does |
|---|---|
| Lobby Home | Opens "Quit Zellige?", the app-exit action |
| Lobby, quit dialog open | Closes it |
| Match in progress | Opens **"Leave the match?"** and pauses the match (time scale 0, like the quit dialog) |
| Leave dialog open | Cancels it; the match continues unchanged |
| Match ended / result shown | Returns to the Lobby (D-L-08 proposal; see §7, Q-B) |

- **Draw order:** the Leave dialog draws above the quit dialog and the result screen (sorting 110 > 100).
- **Fix made during L2:** Unity ignores a nested canvas's "override sorting" when the canvas is created inside an inactive hierarchy. Both dialogs now re-apply their sorting on `Awake`, and the builders re-apply it after activation. This also protects the existing quit dialog after a full "Build or Refresh Game UI".

## 4. Localisation (D8)

- **New visible texts** are keys in `App/TextKeys.cs`: lobby title, mode details, PLAY, vs, the Leave dialog and LOBBY.
- **Showing them:** `UI/LocalizedText.cs` puts a key's text on a label at load time, so scenes store keys, not sentences.
- **Not migrated:** the existing match texts (VICTORY, PLAY AGAIN, the quit dialog).

## 5. Tests

- **EditMode (new):**
  - `Navigation/MatchLifecycleTests` (13): real engine-and-AI matches; recorded once, using the engine's scores, winner and deck count; leave, abandon and duplicate rules; Play Again.
  - `Navigation/NavigationUiTests` (13): three modes on Home; locked cards; Lobby Back; Build Settings; result buttons; Leave dialog; idempotent upgrade; no dialog reads the key; confirm-dialog behaviour.
- **Play Mode (new assembly `Zellige.Tests.PlayMode`, 10 tests):**
  - the real scenes;
  - the Lobby's single Back handler; Back opens and cancels quit;
  - locked cards do nothing; Me vs Computer opens Game with a fresh match;
  - Game opened directly still works;
  - Back → Leave → Cancel; Back → Leave → Confirm → Lobby with one abandon;
  - a full match recorded once → Lobby; a full match → Play Again; Back on the result → Lobby.
  - The full matches run at 40× speed with the AI on both seats.
  - Saved data goes to a temporary folder (`AppData.UseStore`).
- **Results:**
  - **EditMode:** 279 / 279 passed (253 before L2).
  - **Play Mode:** 10 / 10 passed.
  - The golden-master fingerprints are unchanged.
- **Android build:** see the completion report. **No physical device test has been done.** Back on a real device, and the app's lifecycle when paused or killed, are still unverified.

## 6. Owner commit `a8daa4d`: settings changed outside L2

The commit also contains `ProjectSettings.asset` changes that L2 did not make (the L2 brief, D10, says not to change them):

| Setting | Before | After |
|---|---|---|
| `productName` (name under the icon) | `Zllige_ronda_game` | `Zllige Ronda game`; the "Zllige" typo remains, and D10 asks for `Zellige` |
| Android package | `com.pyramidStudio` | `com.pyramidStudio.Zellige` |

Consequences of the package change:
- Android treats it as a **different app**: it installs beside the old one, and data saved under the old package is not visible to the new one (product/05 C4).
- No player data exists yet, so nothing is lost today. It should be settled before any release.

The commit also updated `EditorSettings.asset` (a Unity serialisation upgrade) and added a Burst `lib_burst_generated.txt`.

## 7. Open questions (unchanged by the code)

| # | Question | What the code does until it is answered |
|--:|---|---|
| Q1 | Separate abandoned count in Statistics? | Stored (L1), **not shown** anywhere |
| Q2 | "New game" during a match? | The existing button still restarts at once. The unfinished match is **dropped: neither completed nor abandoned**. A test pins this. |
| Q3 | App killed during a match? | Nothing recorded; no recovery logic |
| Q4 | Unicode profile names? | L1 validation unchanged (Latin only); no name editor |
| Q-B | Back on the result screen → Lobby? | Implemented as the D-L-08 proposal; please confirm |
| Q-C | The Game scene still contains the "Quit Zellige?" dialog, now unreachable there (Back opens Leave). Keep or remove? | Kept, unused |
| Q-D | Package ID and display name (§6) | Left as committed |
