# Zellige Cards V2: Royal Blue / Moroccan Night Edition

**Status: Phase C (full deck) and Phase D (validation) complete, delivered for review.**
- The rev2 prototypes were approved.
- `back/` holds the final back and `faces/` all 40 faces, generated from the approved rev2 design system.
- `source/svg/` holds the 41 editable SVG sources.
- Validation: all 41 cards pass every check (see "Phase D" below).

Nothing in the Unity game was modified: no scene, prefab, script, asset, `.meta` file or setting. `cardsv2/` sits at the Unity project root, outside `Assets/`, so Unity does not import it. The original cards in `Assets/Zellige/Resources/Zellige/Cards/` and `DesignReferences/Cards/Cards.zip` are untouched.

## Folder structure

```
cardsv2/
  back/card_back.png         final back
  faces/card_<suit>_<rank>.png  final 40 faces (original filenames)
  previews/                  final contact sheets and comparisons (Phase D)
  previews/prototypes/       Phase B rev2 (current): card_back + 4 faces, contact sheet, in-game sizes, comparisons
  previews/prototypes_rev1/  Phase B rev1 (archived for comparison) + snapshot of the rev1 generator
  source/gen_cards_v2.py     deterministic generator (PNG + SVG from the same drawing code)
  source/make_previews.py    contact sheets / in-game size simulation / comparisons
  source/svg/                41 editable SVG sources (same drawing code as the PNGs)
  source/qa_validate.py      Phase D validator (reads the rendered PNGs, writes documentation/validation_results.csv)
  source/qa_club_angle.py    measures the lean of every club in a PNG
  source/textures/           (reserved; grain textures are generated in code from fixed seeds)
  documentation/             this file, original_inventory.csv, card_mapping.csv, validation_results.csv
```

Regenerate the deck, previews and validation (run from `cardsv2/`; the original ZIP extracted to a folder):
```
python3 source/gen_cards_v2.py --all --svg
python3 source/make_previews.py --all --orig <extracted Cards folder> --ref ../DesignReferences/Cards/card_design_reference.png
python3 source/qa_validate.py --orig <extracted Cards folder> --unity ../Assets/Zellige/Resources/Zellige/Cards
```
The output is deterministic: the deck run reproduces the five approved rev2 prototypes byte for byte.

---

## Phase A: inspection

### References
| File | Found | Notes |
|---|---|---|
| `DesignReferences/Cards/Cards.zip` | yes | 41 PNG + 41 `.meta` in `Cards/` (the `.meta` files are Unity import settings, not art) |
| `DesignReferences/Cards/card_design_reference.png` | yes | 1536×1024 RGB. One back and one ace of Bastos side by side |

### Original deck: technical properties (all 41 files identical)
- 360 × 540 px, PNG, RGBA 8-bit, no DPI metadata.
- Transparency exists **only** in the rounded corners (radius ≈ 26 px): 424 fully transparent and 392 anti-aliased pixels per card. The card body is opaque.
- Every file in the ZIP is **byte-identical** to the copy in `Assets/Zellige/Resources/Zellige/Cards/` (MD5 per file in `original_inventory.csv`).

### Composition (40-card Spanish-suited Ronda deck)
- Suits: Oros (coins), Copas (cups), Espadas (swords), Bastos (clubs).
- Ranks: 1–7, 10, 11, 12 (no 8 or 9, which is correct for Ronda). Ten ranks per suit, 40 faces.
- Every file was checked visually against its name (contact sheet). The filename pattern `card_<suit>_<rank:02d>.png` matches the content for all 40 faces. There are no duplicates or missing cards.
- **Special cards:** no jokers or extra cards. The three courts are marked with emblems instead of figures:
  - **10 (Sota):** gold 8-point rosette above the medallion, plus 1 gold lozenge
  - **11 (Caballo):** silver horseshoe, plus 2 lozenges
  - **12 (Rey):** gold crown, plus 3 lozenges
  - The suit symbol sits on a tinted octagram medallion.
- **Ace:** one large symbol on a pale octagram halo, with a gold lozenge above and below.
- **Pips (2–7):** fixed layouts (positions in 360×540 units, the same for every suit):

| Rank | Symbol size | Centres |
|---|---|---|
| 1 | 228 | (180,270) |
| 2 | 132 | (180,165) (180,375) |
| 3 | 118 | (180,132) (180,270) (180,408) |
| 4 | 122 | (127,172) (233,172) (127,368) (233,368) |
| 5 | 110 | 4 + (180,270) |
| 6 | 104 | (127/233, 136/270/404) |
| 7 | 96 | (127/233,134) (96/180/264,270) (127/233,406) |

  Oros pips are drawn at 0.88× (the coin fills its box). Bastos lean 32° to the right; the other suits stand upright.
- **Index:** rank numeral (dark suit colour) at top-left, small suit pip under it, and the same pair rotated 180° at bottom-right.
- These layouts match `UI-Design/Generated/tools/gen_cards.py`, the generator of the original deck, which confirms the visual reading.

Full per-file inventory: `original_inventory.csv`. Original → V2 mapping: `card_mapping.csv` (V2 keeps the original filenames).

### Image-generation capability (reported honestly)
- **Local environment:** no image-generation model. Available locally: Python with Pillow, NumPy and **pycairo** (vector rendering), Inkscape, ImageMagick, system fonts.
- **Canva `generate-image` connector:** available, and **used once**: a text-only prompt for a parchment texture. No project file was uploaded. It returned a 200×200 preview through the connector, nearly uniform in colour (standard deviation < 2/255), so it carried no usable texture. The connector gives no full-resolution download for generated media. **It is not used in any card.**
- **Consequence:** all V2 art is deterministic vector work: symbols, ranks, frames, lattice and medallions, plus a procedural grain from fixed seeds. This follows the brief's preference for deterministic composition of ranks, suits, borders and geometry. No AI-generated imagery is in the cards.

---

## Design system

### Palette (from `UI-Design/Specifications/01_visual_identity.md`)
- **Back:** navy_deep `#081226`, navy `#0E1F42`, navy_mid `#143060`, royal `#1E4A94`, a lighter strapwork blue `#4A7FD6`.
- **Gold:** gold_hi `#F3D584` → gold `#D6A93F` → gold_dark `#9A7422`, with gold-ink outlines `#5E4510`.
- **Parchment:** `#FCF5E1` → `#F2E3C0`, edge `#BFA572`.
- **Suits** (main / dark / light), unchanged from the original identity:
  - Oros `#E2A626 / #7C5206 / #F7D676`
  - Copas `#BF3440 / #7E1822 / #E8808A`
  - Espadas `#2B62A8 / #15345F / #8FB4E3`
  - Bastos `#2F8552 / #174A2C / #7CC492`

### Card face template (shared by all 40)
- Parchment gradient, a subtle procedural paper grain (fixed seed) and a soft warm vignette.
- Thin stock edge, a **double gold frame** (2.6 px gradient rule plus a 1 px inner rule), gold lozenges at the top and bottom centre.
- **Zellige 8-point corner stars** on the two free corners. The layout is 180° rotationally symmetric with the indices.
- **Courts** add a third, suit-coloured inner rule, so a court reads as a court at a glance.
- **Index:** C059 Bold numeral (Century Schoolbook design), 40 px tall for every rank, filled with a gradient from the suit's main to dark colour. Two-digit ranks are narrowed slightly instead of shrunk. Under it sits a suit pip sized per suit (sword and club are taller, so they stay legible).
- **Ace and courts:** a quiet **interlaced octagram** (two fine gold strapwork squares) over a faint suit tint, with small gold studs at the eight points. Rev2 made it more subtle.
- **Pip positions and sizes** are identical to the original deck (table above).

### Suit symbols (vector, reused at every size)
| Suit | V2 treatment | Identity kept |
|---|---|---|
| Oros | Gold coin: beaded rim, inner field, khatam (8-point star) with a central boss | coin with star |
| Copas | Red chalice: gold rim, engraved gold band with lozenges, gold knot and foot rim, highlight | chalice silhouette |
| Espadas | Upright blue sword: two-tone blade with fuller, gold cross-guard with round quillons and a central lozenge, gold-wrapped grip, star pommel | upright sword |
| Bastos | Green club: domed head with a gold 8-point inlay, quiet grain, engraved gold collar with lozenges, gold butt cap, leaning 32° | diagonal club (distinct from the sword in greyscale) |

### Card back
- Royal-blue field with a soft central light.
- **Star-and-cross zellige** (8-point stars on a 60 px grid), drawn as interlaced strapwork with one quiet navy star per tile. Rev2 simplified it: no tile outlines, gold dots or sparkles.
- Double gold frame, gold lozenges at mid-edges, four **corner medallions** (16-point gold rosettes).
- **Central medallion:** a 16-point gold rosette, navy heart and gold khatam inside two gold rings, with 8 outward gold lozenge rays. The lattice is darkened around it so the emblem reads at small sizes.
- A thin gold edge keeps the silhouette visible on the navy game table.

### Deliberate departures from the reference image
- The reference's **fleur-de-lis** ornaments are replaced by **Moroccan motifs** (8-point stars, lozenge bands). The fleur-de-lis is a European emblem and doesn't fit an original Moroccan deck.
- The reference ace shows the club **upright**. V2 keeps the original deck's **32° lean** for every Bastos card, so clubs and swords stay distinguishable by silhouette (spec §2.4).
- The reference back's lattice and corner medallions inspired V2's structure, but the lattice geometry, medallions and frame are V2's own construction.

---

## Phase B: prototypes (for review)

| File | Purpose |
|---|---|
| `previews/prototypes/card_back.png` | Back |
| `previews/prototypes/card_bastos_01.png` | Ace (compare with the reference) |
| `previews/prototypes/card_copas_05.png` | Mid pip layout |
| `previews/prototypes/card_espadas_07.png` | Densest pip layout |
| `previews/prototypes/card_oros_12.png` | Court (Rey) with emblem and lozenges |
| `previews/prototypes/prototype_contact_sheet.png` | All prototypes at 75% |
| `previews/prototypes/prototype_game_sizes.png` | Each card at the four in-game sizes (hand 176, deck 143, table 134, opponent 116 px wide) on the table colour |
| `previews/prototypes/prototype_vs_original.png` | V2 next to the original card |
| `previews/prototypes/prototype_vs_reference.png` | V2 next to the approved reference |
| `source/svg/*.svg` | Editable sources. Verified: Inkscape renders `card_bastos_01.svg` within 1.1/255 mean difference of the PNG |

**Checks done on the prototypes:**
- All are 360 × 540, RGBA, with the same 26 px corner radius.
- Only about 90 anti-aliased corner pixels differ from the original alpha mask; the body is opaque.
- All are legible at the smallest in-game size (116 px).

## Phase B rev2: refinements after review

| Request | Change in rev2 | Verification |
|---|---|---|
| Back: keep the medallion, 4 corner rosettes and double gold border | Kept | Visual (`prototype_vs_previous.png`) |
| Back: simplify the lattice | Same star-and-cross geometry (60 px grid). Removed the per-tile inner star outline and gold centre and the gold sparkles in the crosses; strapwork slightly thinner and calmer (`#4677CC`, 80%) | Visual; 116 px sheet |
| Back: drop small details that merge on mobile | Removed the 32-bead ring and the 8 small lozenges inside the medallion. Rays reduced from 16 to 8 larger lozenges. Removed the corner rosettes' tiny centre dot | `prototype_opponent_116px.png` |
| Faces: keep parchment, frame, rank/suit positions, pip layouts | Unchanged (same layout table and index code) | Sword pip centres (blue colour mass) match the original to within 3 px; x positions identical |
| Bastos: keep 32° if verified against the original | **Verified** by measuring each club's main axis from the pixels: original `card_bastos_01/02/05/07/12` = **32.0°** for every club; V2 rev2 ace = **32.1°**. Kept | `python3 source/qa_club_angle.py <png>...` |
| Bastos: central illustration 8–10% smaller | `CENTRE_SCALE = {"bastos": 0.91}` for the ace and court centre symbol (pips unchanged) | Ace club length along its axis: rev1 198.7 px → rev2 181.0 px = **0.911** |
| Pale geometric background more subtle | Medallion tint 38%/18% → 20%/7%; strapwork bands thinner (ace 1.6 px gold at 70%, courts 2.0 px); inner rule and studs lighter. The inner ring was removed | Visual |

New previews in `previews/prototypes/`:
- `prototype_vs_previous.png`: rev1 next to rev2.
- `prototype_opponent_116px.png`: original, rev1 and rev2 at the 116 px opponent size, with rev2 zoomed 2× (nearest neighbour) to show the real pixels.
- Regenerated: `prototype_vs_reference.png`, `prototype_vs_original.png`, `prototype_game_sizes.png`, `prototype_contact_sheet.png`, and the SVG sources.

Rev2 technical checks:
- All five prototypes are 360 × 540 RGBA.
- The corner alpha matches the original mask except for 88–93 anti-aliased corner pixels.

## Phase C: full deck production

- **Command:** `gen_cards_v2.py --all --svg`. It wrote `back/card_back.png`, the 40 faces in `faces/` and 41 SVGs in `source/svg/`.
- **Design system:** the approved rev2 system is applied unchanged to every card:
  - the same template, index and medallion code;
  - pip layouts from the original deck;
  - `CENTRE_SCALE` 0.91 for the Bastos ace and courts.
- **Filenames:** identical to the originals (`card_back.png`, `card_<suit>_<rank:02d>.png`).
- **Export settings:** each card is rendered at 4× (1440×2160) with cairo, downsampled with Lanczos to 360×540, and saved as 8-bit RGBA PNG (non-interlaced).
- **Reproducibility:** the five prototype cards from this run are byte-identical to the approved rev2 prototypes.

## Phase D: validation

`source/qa_validate.py` checks the **rendered PNGs** (not the generator's data). Results per card are in `documentation/validation_results.csv`.

**Result: 41 / 41 PASS, 0 errors, 0 inconsistencies.**

| Check | Method | Result |
|---|---|---|
| Exactly 1 back + 40 faces, no missing or extra file | Output folders compared with the 41 original filenames | 41 / 41, names identical to the originals |
| No duplicates | MD5 of every PNG | 41 unique |
| SVG sources | One SVG per card, root size read from the XML | 41 / 41, 360×540 |
| Dimensions and format | PIL | All 360 × 540, RGBA, 8-bit |
| Transparency | Corners transparent, body fully opaque; opaque mask compared with the original's | All pass; 88 (back) / 93 (faces) anti-aliased corner pixels differ, same 26 px radius |
| Suit | Colour of the dark ink in the top-left index, nearest suit | 40 / 40 correct |
| Rank, pips 2–7 | Symbol silhouettes counted (suit colour + gold, holes filled) | 24 / 24 equal to the rank |
| Pip positions | Same detector on the **original** card; every V2 pip matched to the nearest original pip | Max offset 3.7 px (Bastos), ≤ 2.1 px for the others. These are centroid shifts from the new symbol shapes; the layout is the same |
| Aces | One central symbol in the medallion zone | 4 / 4 |
| Courts | One central symbol, number of gold lozenges, emblem type (rosette / horseshoe / crown) | 12 / 12 (10: 1 + rosette, 11: 2 + horseshoe, 12: 3 + crown) |
| Index symmetry | Ink of the top-left index compared with the 180°-rotated bottom-right index (IoU) | Min 0.971 |
| Bastos angle | Main axis of every club silhouette | 31.9–32.1° on all 31 clubs (original: 32.0°) |
| Originals untouched | MD5 of `Assets/Zellige/Resources/Zellige/Cards/*.png` and the ZIP copy compared with `original_inventory.csv` | Unchanged |
| Unity project untouched | `git status` | Same entries as before this work. Only `cardsv2/` and the user-provided `DesignReferences/` are untracked |

**Validator self-checks:**
- The same detectors were run on the **original** deck and find the correct counts there too, so they aren't tuned to V2 only.
- A mislabelled card fails. For example, `copas_05` checked as rank 6 gives 5 symbols, so it fails.
- During development the detectors first reported false failures; none came from the cards:
  - paper grain broke the index comparison;
  - cups split at the stem;
  - neighbouring coins merged;
  - the gold collar cut clubs in two, so the six of Bastos read 33.5° from the domed head alone.

  Each was traced to the detector and fixed there; the cards were not changed.

**Visual previews (`previews/`):**
| File | Content |
|---|---|
| `contact_sheet_faces.png` | All 40 faces, one row per suit (oros, copas, espadas, bastos), 50% |
| `back_full.png` | The back at 100% |
| `deck_vs_original_<suit>.png` | Every card: original row above the V2 row, per suit |
| `deck_vs_original.png` | Sample: back + oros 1–4 side by side |
| `deck_vs_reference.png` | Back and ace of Bastos next to the approved reference |
| `deck_game_sizes.png` | All 41 cards at hand / deck / table / opponent size (176 / 143 / 134 / 116 px wide) on the table colour |

**Visual review:**
- Every face matches its original in rank, suit, layout, court emblem and lozenge count.
- All cards are identifiable at the 116 px opponent size.
- The sevens stay distinct, and the oros_07 middle row (coins almost touching, as in the original layout) still reads as three coins.

## Known limitations / open points for review
1. **Numeral font:** C059 Bold (URW base35, installed on this machine, AGPL-3 with font exception, per /usr/share/doc/fonts-urw-base35/copyright) is used only to rasterise the numerals into the art; it is not shipped as a font. If you'd rather use an OFL font (Lora Bold, as `01_visual_identity.md` suggests), the file has to be downloaded and passed in. That's a one-line change.
2. **File size:** V2 PNGs are 163–276 KB (7.7 MB for 41 files), against 1.7 MB for the original 41, because of the paper and grain texture. Memory in Unity is the same (360×540 RGBA, compressed on import). If size matters, the grain can be removed or reduced.
3. **Club orientation:** a diagonal lean is kept for identity and greyscale legibility. An upright club like the reference is possible, but it would weaken the sword/club silhouette difference.
4. **Opponent size (116 px):** numerals and index pips are about as legible as the originals'. Fine details such as the cup band lozenges, sword grip wrap and coin beads blend into texture at that size, which is expected and doesn't affect identification. The index is unchanged because rank and suit positions are fixed.
5. **SVG size:** the SVGs embed the paper and navy grain as bitmaps, so they total 57 MB (1.3–1.9 MB each). The vector layers stay editable in Inkscape or Illustrator.
6. **Not integrated:** the cards are not in Unity. To adopt them, copy `back/` and `faces/` over `Assets/Zellige/Resources/Zellige/Cards/` while **keeping the existing `.meta` files**, so GUIDs and import settings stay. `ArtImportSettings` re-applies the import settings. Do this only when you decide to.
7. **Not verified on device:** the size simulation is an offline approximation at 1920×1080 reference. Real Android screens should be checked after integration.
