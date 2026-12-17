# Zellige UI V2: panel and dialog (Royal Blue / Moroccan Night Edition)

**Status:** prototypes **approved on 2026-12-16**. They are the final assets: the generator is deterministic, and a fresh run reproduces every file byte for byte. **Not integrated:** Unity still uses the current sprites.
- Nothing in `Assets/` was modified: no sprite, `.meta`, scene, prefab, script or setting.
- `uiv2/` sits at the project root, outside `Assets/`, so Unity does not import it.

**Phase A audit:** `cardsv2/documentation/ui_dialog_panel_audit.md`.

**Reference:** `DesignReferences/Cards/ui_dialag_&panel` (PNG 1536×1024, no extension). The path given in the brief, `DesignReferences/Previous/ui_dialag_&panel.png`, doesn't exist.

## Folder structure

```
uiv2/
  panel/ui_panel.png               drop-in frame for Assets/.../UI/ui_panel.png
  panel/ui_pattern_zellige.png     companion: seamless zellige tile (panels and dialogs)
  dialog/ui_dialog.png             drop-in frame for Assets/.../UI/ui_dialog.png
  dialog/ui_dialog_crest.png       companion: top medallion
  dialog/ui_dialog_divider.png     companion: title / action-row divider
  source/gen_ui_v2.py              deterministic generator (PNG + SVG from the same drawing code)
  source/make_ui_previews.py       in-context mockups (Unity Sliced / Tiled / tint / RectMask2D emulated)
  source/qa_ui_v2.py               technical checks
  source/svg/*.svg                 editable sources (5)
  previews/                        sprite sheet, in-context mockups, stretch test, reference comparison
  documentation/README.md          this file
```

**Regenerate** (from `uiv2/`):
```
python3 source/gen_ui_v2.py
python3 source/make_ui_previews.py --assets ../Assets/Zellige/Resources/Zellige/UI --ref "../DesignReferences/Cards/ui_dialag_&panel"
python3 source/qa_ui_v2.py --assets ../Assets/Zellige/Resources/Zellige/UI
```

## Asset inventory

| File | Size | Format | Transparency | Intended Unity rendering | Replaces |
|---|---|---|---|---|---|
| `panel/ui_panel.png` | 160×160 | PNG RGBA 8-bit | Body 93→95% opaque (as current); soft drop shadow in the margin; transparent outside | **Sliced**, border **48/48/48/48** (unchanged). Works at the multipliers in use: 0.6, 1.2, 1.4 | `ui_panel.png` (same size, border and visible body box (10,8)–(150,148)) |
| `dialog/ui_dialog.png` | 256×256 | PNG RGBA 8-bit | Body 97→98.5% opaque (as current); drop shadow; transparent outside | **Sliced**, border **72/72/72/72** (unchanged), multiplier 1 | `ui_dialog.png` (same size, border and body box (12,10)–(244,244)) |
| `panel/ui_pattern_zellige.png` | 120×120 | PNG RGBA 8-bit | Fully translucent: transparent between the lines, strapwork at most 49% alpha (most of it far lower); meant to sit over a frame body | **Tiled**, no border, seamless (pitch 60, same lattice as the card back) | new |
| `dialog/ui_dialog_crest.png` | 240×112 | PNG RGBA 8-bit | Transparent background | **Simple**, `preserveAspect`. Row 56 (its centre) sits on the dialog's gold rim | new |
| `dialog/ui_dialog_divider.png` | 480×24 | PNG RGBA 8-bit | Transparent background | **Sliced**, border **L 64, R 64, T 0, B 0** (stretches width only) | new |

**SVG sources:** one per PNG. Rendered by Inkscape, they match the PNGs within 0.4–1.5/255 mean difference. The drop shadow is embedded in the SVG as a small blurred raster, because cairo can't write SVG blur filters; everything else is vector.

## Design decisions

**One family with the cards.** The palette, gold gradient (`#F3D584 → #D6A93F → #9A7422`, ink `#5E4510`) and 8-point and 16-point rosettes come from `cardsv2/source/gen_cards_v2.py`:
- the corner jewels are the card back's corner rosettes;
- the crest is the card back's central medallion;
- the zellige tile is the card back's lattice.

**Shared frame across panel and dialog** (brief §4):
- identical rim (2.6 px gold), inner rule (1.2 px at 7 px inset), dark band between them, gold tones, and lozenges closing the rule beside each jewel;
- the dialog's corner jewels are larger (R 19 vs 11.5), which matches its larger corner area.

**Restraint (brief §3–4):** no ornament enters the content area. The jewels sit on the frame corners, and the body is plain royal-night blue, so text stays legible. Measured contrast on the body gradient: Ivory 11.0–14.4:1, Gold 7.2–9.4:1, Silver 8.2–10.7:1 (WCAG AA needs 4.5:1).

**Built for 9-slicing** (the most important technical decision):
- Ornaments exist **only in the four corner squares**, which Unity never scales.
- The edge slices carry only **straight rules**, identical along the stretch direction. The checker verifies this: zero change along x across every stretched column.
- The centre is a **plain vertical gradient**, which stretches cleanly.
- That's why the reference's **mid-edge lozenges, top medallion and zellige texture are not baked into the frames**: under Sliced they would stretch or smear at the 11 sizes in use.
  - The texture became the **Tiled** `ui_pattern_zellige`.
  - The medallion became the separate `ui_dialog_crest`.
  - The title rule became the stretch-safe `ui_dialog_divider`.

**Compatible with today's code (drop-in):**
- **Kept:** the same pixel size, border and visible body box as the sprites they replace. Titles, buttons, avatars and capsules keep their spacing from the visible edge.
- **Translucency:** the body keeps the current slight translucency.
- **Corner clearance:** the panel corner jewels clear the HUD avatar circle and capsule (checked with the real layout from `GameScreenBuilder`).
- **Tints:** the frames work under the disabled grey tint and the lobby's 35% inner panel.

**No functional content in any sprite:** no title, message, button or label. All of that stays Unity's (TextMeshPro and `UiKit.Button`). Text in the previews only simulates what Unity draws.

**Departures from the reference:**
- thinner gold rails;
- smaller corner jewels;
- no mid-edge lozenges (not stretch-safe);
- the zellige texture is quieter;
- the result dialog gets no top crest, because its victory/defeat illustration starts about 35 px from the top edge and already acts as the crest.

## Two levels of adoption

1. **Drop-in (no code change):** replace `ui_panel.png` and `ui_dialog.png` and keep their `.meta` files. All 11 usages get the new frame. Previews: column 2 of `prototype_panel_in_context.png` and `prototype_dialog_in_context.png`.
2. **Full kit (builder change, needs approval):**
   - **Zellige layer:** a child `Image` (Tiled, `ui_pattern_zellige`, raycast off) inset about 9 px inside the frame, under a `RectMask2D` with softness about 26–40 so it fades before the corner jewels.
   - **Crest:** on `ConfirmDialog`, `QuitDialog` and `OnlineLobbyPanel` (not the result dialog), a child `Image` with `ui_dialog_crest` anchored top-centre at y = −11.3, so its row 56 sits on the rim.
   - **Divider:** `ui_dialog_divider` under the title.
   - **Code touched:** `UiKit`, `ConfirmDialog`, `QuitDialog`, `OnlineLobbyPanel`, `LobbyScreen`, `GameScreenBuilder`, plus `ArtImporter.Borders["ui_dialog_divider"] = (64, 0, 64, 0)`. The new sprites also need `.meta` files created by Unity on import.

   Previews: column 3 of the in-context sheets.

## Validation done (`qa_ui_v2.py`: PASS)

- **Sizes:** all 5 assets match the table above and are RGBA.
- **Body box:** the drop-in frames' visible body box (alpha ≥ 200) equals the current sprites': (10,8,150,148) and (12,10,244,244).
- **Stretched slices:**
  - the panel, dialog and divider stretched columns show **0** change along x (premultiplied colour);
  - the left/right edge slices change along y by at most 2 levels per row, which is just the stretched gradients;
  - two earlier leaks were found and fixed: a corner lozenge's anti-aliasing crossing the 48 px panel corner, and the divider's fade crossing its 64 px cap.
- **Pattern tile:** seamless by construction (lattice pitch 60 divides the 120 tile); no seam visible in the tiled mockups.
- **Visual review:**
  - `prototype_stretch_test.png`: 11 sizes, including extremes such as 180×420 and 1200×300; no distortion.
  - In-context sheets: no ornament collides with code-placed content in the HUD panels, scoreboard, mode cards, confirm dialog or result dialog.

## Final files (approved)

| File | MD5 |
|---|---|
| `panel/ui_panel.png` | `a19ae6a11287c71442d7379246b42219` |
| `dialog/ui_dialog.png` | `a7751a25a96dbb09c2f8a76487d33af1` |
| `panel/ui_pattern_zellige.png` | `fe52f1d59fe71066aab78c122bbce196` |
| `dialog/ui_dialog_crest.png` | `362732342460e67f62b646cab060370f` |
| `dialog/ui_dialog_divider.png` | `80a3bdde1530e5bb24e58a3e74abe39d` |

## Integration steps (when you decide; not done)

**Drop-in frames.** Copy the two PNGs over the existing ones. **Don't touch the `.meta` files**: they hold the GUIDs referenced by `Lobby.unity` and `Game.unity` and the import settings.
```
cp uiv2/panel/ui_panel.png   Assets/Zellige/Resources/Zellige/UI/ui_panel.png
cp uiv2/dialog/ui_dialog.png Assets/Zellige/Resources/Zellige/UI/ui_dialog.png
```

**After copying, verify:**
- MD5 matches the table above;
- both `.meta` files are unchanged (`git diff -- '*.meta'` is empty);
- the 9-slice borders are still 48 and 72 in the Sprite Editor (`ArtImporter` re-applies them);
- Lobby (mode cards, inner frame, online and quit dialogs) and Game (HUD plates, scoreboard, leave/quit/result dialogs) look right in Play Mode.

**Rollback:** `git checkout -- Assets/Zellige/Resources/Zellige/UI/ui_panel.png Assets/Zellige/Resources/Zellige/UI/ui_dialog.png`.

**Companion sprites:** these need code changes, so they're a separate step (see "Two levels of adoption").

## Limitations

1. **Emulated previews:** the mockups approximate Unity's Sliced/Tiled drawing in Python. They are not Editor or device screenshots, and TextMeshPro fonts differ from the preview fonts.
2. **Resolution:** sprites are 1:1 with the 1920×1080 canvas, like the current set. On 1440p phones Unity upscales them by about 1.33, as it does today. Sharper @2x versions would need `ArtImporter` changes (border values and pixels per unit).
3. **Shadow in SVG:** the drop shadow is a raster inside the SVGs.
4. **Not produced yet:** the remaining replacement assets (any other containers you want restyled, e.g. `ui_callout`, `ui_score_capsule`, buttons) and any integration. Both wait for approval.
