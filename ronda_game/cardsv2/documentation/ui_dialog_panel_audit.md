# Zellige UI: panel and dialog asset audit (Phase A)

Read-only audit, 2026-12-16. Nothing in `Assets/` was modified.

**Sources:**
- PNG pixels and `.meta` files.
- `Lobby.unity` and `Game.unity` parsed object by object (saved scene state).
- The builder scripts that generate those scenes.
- `Assets/Zellige/Scripts/Editor/ArtImporter.cs`.
- The original generator in `UI-Design/Generated/tools/`.

**Reference image:** the brief names `DesignReferences/Previous/ui_dialag_&panel.png`. That path doesn't exist. The file is at **`DesignReferences/Cards/ui_dialag_&panel`**: same name, no `.png` extension, PNG 1536×1024 RGB, saved 2026-12-16. It was used from there and not moved or renamed.

## 1. How UI sprites reach the screen

- **Loading:** every UI sprite is loaded **dynamically by name** via `SpriteLibrary.Get("UI/<name>")` (`UiKit.cs:45-53`, `Resources.Load<Sprite>("Zellige/" + path)`). The scenes also store a serialized reference, because the builders write it into the scene. Replacing a PNG while keeping its `.meta` (GUID) updates both.
- **Image creation:** `UiKit.Image(...)` (`UiKit.cs:139-153`) sets `color = white` when a sprite exists. If `sprite.border` is non-zero it sets **`Image.Type.Sliced`** and `pixelsPerUnitMultiplier = borderScale`. So the rendering mode is decided by the sprite's 9-slice border, not set by hand.
- **Borders are enforced on import:** `ArtImporter.OnPreprocessTexture` (`ArtImporter.cs:69-88`) re-applies these settings to everything under `Assets/Zellige/Resources/Zellige/`: Sprite, Single, no mipmaps (except cards), bilinear, clamp, max 2048, CompressedHQ, and **the `spriteBorder` from its `Borders` table**. A replacement sprite therefore gets the border of the name it replaces, whatever is in its `.meta`.
- **Canvas:** both scenes use Scale With Screen Size, 1920×1080, Expand, reference PPU 100. Sprites import at 100 PPU, so 1 sprite pixel = 1 canvas unit when `pixelsPerUnitMultiplier = 1`. A multiplier m draws the borders at `border / m` canvas units.

## 2. Inventory: panels, dialogs and other background containers

Path prefix: `Assets/Zellige/Resources/Zellige/UI/`. Borders are given as Unity's L, B, R, T. "Alpha" columns: fully transparent pixels / semi-transparent pixels.

| Asset | Size | Format | Alpha (0 / partial) | GUID | 9-slice border | Rendering mode in scenes | Loaded by script |
|---|---|---|---|---|---|---|---|
| `ui_panel.png` | 160×160 | PNG RGBA 8-bit | 112 / 24 737 | `2076a170b51bf454f9889316b20e3d46` | 48, 48, 48, 48 | Sliced (multiplier 0.6 / 1.2 / 1.4) | yes: `LobbyScreen.cs:197, 220`, `GameScreenBuilder.cs:225, 268`; fallback in `ConfirmDialog.cs:112`, `QuitDialog.cs:111`, `GameScreenBuilder.cs:362`, `OnlineLobbyPanel.cs:169` |
| `ui_dialog.png` | 256×256 | PNG RGBA 8-bit | 123 / 62 864 | `20a9255aeaadf3e48828232f0da59b7f` | 72, 72, 72, 72 | Sliced (multiplier 1) | yes: `ConfirmDialog.cs:112`, `QuitDialog.cs:111`, `GameScreenBuilder.cs:362`, `OnlineLobbyPanel.cs:169` |
| `ui_callout.png` | 520×140 | PNG RGBA | 13 754 / 27 563 | `cf17d9a4ea6f1524bb9a505673c6657c` | 110, 0, 110, 0 | Sliced (horizontal only) | yes: `GameScreenBuilder.cs:331` |
| `ui_score_capsule.png` | 240×80 | PNG RGBA | 640 / 18 082 | `882e565d1d0c1b04e8783a1cf319d2de` | 44, 0, 44, 0 | Sliced (horizontal only) | yes: `GameScreenBuilder.cs:245, 281, 294`, `OnlineLobbyPanel.cs:184` |
| `bg_table_main.png` | 1920×1080 | PNG **RGB** | none (opaque) | `163bc28cfe4ab4744bd86fbdeab71b9c` | 80, 80, 80, 80 | **Tiled** with `fillCenter = false` (frame only) | yes: `LobbyScreen.cs:189-194`, `GameScreenBuilder.cs:41, 215` |
| `ui_card_slot.png` | 360×540 | PNG RGBA | 2 359 / 192 041 | `c0774177d5cbc3446b25f7468f8cee2c` | none | not referenced | **unused** (no scene reference, no script reference) |
| `ui_btn_primary.png` / `ui_btn_secondary.png` | 240×112 | PNG RGBA | 700 / 9 435 and 700 / 11 245 | `f682b11a…` / `380d20dc…` | 44, 48, 44, 40 | Sliced | yes: `UiKit.cs:191`, `LobbyScreen.cs:129`. These are the dialog action buttons, not backgrounds; listed because they sit on the dialog |
| `illus_victory.png` / `illus_defeat.png` | 512×320 | PNG RGBA | mostly transparent | `a72ca4ba…` / `f4c6289b…` | none | Simple, `preserveAspect` | yes: `GameScreenBuilder.cs:364-365`. Crest art at the top of the result dialog |

**Not containers:** `frame_avatar`, `ui_turn_ring`, `ui_dealer_chip`, the icons, the avatars and `fx_card_select`. They aren't panel or dialog backgrounds.

**Flat-colour containers (no sprite):**
- every dialog's **Overlay** dim: `Color(0.02, 0.04, 0.1, 0.75)`;
- the lobby **Background**: `Palette.NavyDeep`;
- the scoreboard **Divider**: silver at 35%.

**Copies outside Unity:** `UI-Design/Exported/ui_panel.png` and `ui_dialog.png` are byte-identical to the Unity copies. The generator is `UI-Design/Generated/tools/gen_ui.py` (`panel()`) and `gen_ui_extra.py` (`dialog()`).

## 3. Every scene usage of `ui_panel` and `ui_dialog`

Size is the RectTransform size in canvas units. Tint is `Image.color`.

| Scene object | Sprite | Size | Multiplier | Border drawn at | Tint | Built by |
|---|---|---|---|---|---|---|
| `Lobby Canvas/Background/Inner Panel` | ui_panel | stretched, inset 104 | **0.6** | 80 | white, **α 0.35** | `LobbyScreen.cs:196-200` |
| `Lobby Canvas/VsComputer Card`, `Online1v1 Card` | ui_panel | 460×500 | 1.2 | 40 | white | `LobbyScreen.BuildModeCard` |
| `Lobby Canvas/Online2v2 Card` | ui_panel | 460×500 | 1.2 | 40 | **(0.72, 0.75, 0.82, 0.85)**, disabled look | `LobbyScreen.BuildModeCard` line 222 |
| `Zellige Canvas/Human Panel`, `Opponent Panel` | ui_panel | **425×132** | 1.4 | 34 | white | `GameScreenBuilder.cs:225, 268` |
| `Zellige Canvas/Scoreboard` | ui_panel | 330×220 | 1.4 | 34 | white | `GameScreenBuilder.cs` (scoreboard) |
| `Lobby Canvas/Quit Dialog/Overlay/Panel` | ui_dialog | 760×420 | 1 | 72 | white | `QuitDialog.cs:111-112` |
| `Zellige Canvas/Quit Dialog/Overlay/Panel` | ui_dialog | 760×420 | 1 | 72 | white | `QuitDialog` |
| `Zellige Canvas/Leave Match Dialog/Overlay/Panel` | ui_dialog | 760×420 | 1 | 72 | white | `ConfirmDialog.cs:112-113` |
| `Zellige Canvas/Result Overlay/Panel` | ui_dialog | 820×600 | 1 | 72 | white | `GameScreenBuilder.cs:362-363` |
| `Lobby Canvas/Online Panel/Overlay/Panel` | ui_dialog | **1040×720** | 1 | 72 | white | `OnlineLobbyPanel.cs:169-170` |

`ui_panel` serves **four different jobs** (HUD plate, scoreboard, lobby mode card, faint full-screen inner frame) at three border scales. `ui_dialog` serves **three dialog layouts**. Similar names don't mean similar jobs: `ui_card_slot` is a card-shaped placeholder, not a panel, and is unused.

## 4. Layout facts inside the containers (from the builders; they constrain the artwork)

All positions are relative to the container's rect.

**Current sprite geometry** (from `gen_ui.py`, confirmed against the pixels):
- **`ui_panel`:** visible body (10,8)–(150,148), radius 24, body α 232→240 (about 93%), silver rims at 2 px and 1 px, soft drop shadow in the margin.
- **`ui_dialog`:** body (12,10)–(244,244), radius 28, body α 246→250, silver rim 2.5 px, silver rule, gold rule, four small gold 8-point stars at (36,34)… inside the 72 px corners, drop shadow.

**Confirm, Quit and Leave dialog (760×420):**
- Title box top about 60 from the top edge; 56 pt Gold.
- Message at the centre.
- Two 260×88 buttons, bottom about 56 from the bottom edge, x ±150.

**Result dialog (820×600):**
- The illustration box (416×260) starts **about 35** from the top edge; title "VICTORY" below it, then the score and buttons.

**Online dialog (1040×720):** title box top about 50 from the top edge.

**HUD panel (425×132, multiplier 1.4):**
- Avatar circle Ø116 centred 70 px from the left edge.
- Turn ring Ø150 overflows the panel.
- Captured capsule 106×50 ends about 23 px from the right edge.

**Mode card (460×500, multiplier 1.2):** name about 70 from the top, Play button at the bottom.

**Consequences for the redesign:**
1. **Size and borders must stay** at 160×160 / 48 and 256×256 / 72, or `ArtImporter` and the multipliers above draw the frames at the wrong thickness. Changing them is a code change.
2. **Sliced stretches the centre of every edge and the whole centre.** Anything centred on an edge (the reference's mid-edge lozenges and top medallion) or patterned in the centre (its zellige texture) would distort when the panel is resized. Corners are the only parts that never distort.
3. **No room inside the top border for a medallion.** Dialog titles start about 35–60 px below the top edge, so a top medallion must be a **separate Image** sitting on, and above, the top rim.
4. **Any panel art must survive:** a grey tint (disabled mode card), 35% alpha (lobby inner frame) and 34 px borders at 132 px height (HUD).
5. **The current body is slightly translucent** (93–98%), so the table shows through.

## 5. Risks if the panel or dialog sprites are replaced

| Change | Could affect |
|---|---|
| Different PNG size or visual body box | Spacing of all code-placed content (titles, buttons, avatar, capsules) against the visible edge, in all 11 usages above |
| Different border | `ArtImporter` re-imposes 48 / 72 on import; art and slices would not line up |
| Ornaments in edge or centre slices | Stretched or distorted at the 11 different sizes |
| Opaque body (vs 93–98%) | Lobby inner frame and HUD plates look heavier; small, intended |
| Replacing a file without its `.meta` | New GUID; the serialized scene references break until the scenes are rebuilt |
| New companion sprites (medallion, pattern, divider) | Only visible after a **builder change** (`ConfirmDialog`, `QuitDialog`, `GameScreenBuilder`, `OnlineLobbyPanel`, `LobbyScreen`) plus an `ArtImporter.Borders` entry. Not part of a drop-in |
