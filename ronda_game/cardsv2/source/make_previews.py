"""Preview sheets for Cards V2 (review only; nothing here is a game asset).

  python3 make_previews.py --prototypes --orig DIR --ref FILE
  python3 make_previews.py --all        --orig DIR --ref FILE

--orig: folder with the original 41 PNGs (extracted from DesignReferences/Cards/Cards.zip)
--ref : DesignReferences/Cards/card_design_reference.png
In-game display sizes come from Assets/Zellige/Scripts/UI/GameScreen.cs (CardView.BaseSize 168x252
times HandScale 1.05, DeckScale 0.85, TableScale 0.8, OpponentScale 0.69) at the 1920x1080 reference.
"""
import argparse
import sys
import os

from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gen_cards_v2 import PROTOTYPES, RANKS, SUIT_ORDER, face_name

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
FELT = (20, 48, 96)            # navy_mid table felt
BG = (14, 20, 36)
FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
GAME_SIZES = [("hand 176x265", 1.05), ("deck 143x214", 0.85), ("table 134x202", 0.80), ("opponent 116x174", 0.69)]


def label(d, xy, text, size=16, fill=(220, 226, 236)):
    d.text(xy, text, font=ImageFont.truetype(FONT, size), fill=fill)


def load(folder, name):
    return Image.open(os.path.join(folder, name + ".png")).convert("RGBA")


def sheet(cards, cols, scale, title, bg=BG, pad=14):
    w, h = int(360 * scale), int(540 * scale)
    rows = (len(cards) + cols - 1) // cols
    img = Image.new("RGB", (pad + cols * (w + pad), 46 + rows * (h + pad + 22)), bg)
    d = ImageDraw.Draw(img)
    label(d, (pad, 12), title, 20)
    for i, (name, im) in enumerate(cards):
        x, y = pad + (i % cols) * (w + pad), 46 + (i // cols) * (h + pad + 22)
        t = im.resize((w, h), Image.LANCZOS)
        img.paste(t, (x, y), t)
        label(d, (x, y + h + 3), name.replace("card_", ""), 13)
    return img


def game_sizes(cards, title):
    """Each card at the four in-game sizes on the table colour (canvas at 1920x1080 reference)."""
    pad = 18
    row_h = int(252 * 1.05) + 40
    col_w = sum(int(168 * s) + 12 for _, s in GAME_SIZES) + 30
    img = Image.new("RGB", (pad + 2 * col_w, 50 + row_h * ((len(cards) + 1) // 2)), FELT)
    d = ImageDraw.Draw(img)
    label(d, (pad, 12), title, 20)
    for i, (name, im) in enumerate(cards):
        cx, cy = pad + (i % 2) * col_w, 50 + (i // 2) * row_h
        x = cx
        for lab, s in GAME_SIZES:
            w, h = int(168 * s), int(252 * s)
            t = im.resize((w, h), Image.LANCZOS)
            img.paste(t, (x, cy), t)
            label(d, (x, cy + h + 2), lab.split()[0], 12, (200, 210, 230))
            x += w + 12
    return img


def compare(pairs, title, left="original", right="V2"):
    pad, w, h = 14, 240, 360
    img = Image.new("RGB", (pad + len(pairs) * (2 * w + 3 * pad), 70 + h + 30), BG)
    d = ImageDraw.Draw(img)
    label(d, (pad, 12), title, 20)
    for i, (name, a, b) in enumerate(pairs):
        x = pad + i * (2 * w + 3 * pad)
        for j, im in enumerate((a, b)):
            t = im.resize((w, h), Image.LANCZOS)
            img.paste(t, (x + j * (w + pad), 46), t)
            label(d, (x + j * (w + pad), 50 + h), f"{name.replace('card_', '')} - {(left, right)[j]}", 13)
    return img


def opponent_size(rows, title, w=116):
    """Original / previous / current side by side at the smallest in-game size, plus a 2x zoom of
    the same pixels (nearest neighbour) to inspect what the player actually gets."""
    h = int(round(w * 1.5))
    pad, gap = 16, 6
    cols = len(rows[0][1])
    img = Image.new("RGB", (pad + len(rows) * (cols * (w + gap) + 2 * pad), 70 + h + 30 + 2 * h + 20), FELT)
    d = ImageDraw.Draw(img)
    label(d, (pad, 12), title, 20)
    for i, (name, ims) in enumerate(rows):
        x0 = pad + i * (cols * (w + gap) + 2 * pad)
        label(d, (x0, 44), name.replace("card_", ""), 13)
        for j, (tag, im) in enumerate(ims):
            t = im.resize((w, h), Image.LANCZOS)
            img.paste(t, (x0 + j * (w + gap), 64), t)
            label(d, (x0 + j * (w + gap), 66 + h), tag, 11, (200, 210, 230))
        cur = ims[-1][1].resize((w, h), Image.LANCZOS).resize((w * 2, h * 2), Image.NEAREST)
        img.paste(cur, (x0, 90 + h), cur)
    return img


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--prototypes", action="store_true")
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--orig", required=True)
    ap.add_argument("--ref", required=True)
    ap.add_argument("--prev", help="folder with the previous prototype revision (for comparison)")
    a = ap.parse_args()

    if a.prototypes:
        folder = os.path.join(ROOT, "previews", "prototypes")
        names = ["card_back"] + [face_name(s, r) for s, r in PROTOTYPES]
        out = os.path.join(ROOT, "previews", "prototypes")
        cards = [(n, load(folder, n)) for n in names]
        tag = "prototype"
    else:
        names = ["card_back"] + [face_name(s, r) for s in SUIT_ORDER for r in RANKS]
        out = os.path.join(ROOT, "previews")
        cards = [("card_back", load(os.path.join(ROOT, "back"), "card_back"))] + \
                [(n, load(os.path.join(ROOT, "faces"), n)) for n in names[1:]]
        tag = "deck"

    if a.prototypes:
        sheet(cards, 5, 0.75, "Zellige Cards V2 - prototypes (back + one face per suit), 75%").save(
            os.path.join(out, "prototype_contact_sheet.png"))
    else:
        faces = cards[1:]
        sheet(faces, 10, 0.5, "Zellige Cards V2 - all 40 faces (rows: oros, copas, espadas, bastos), 50%").save(
            os.path.join(out, "contact_sheet_faces.png"))
        sheet([cards[0]], 1, 1.0, "Zellige Cards V2 - back, 100%").save(os.path.join(out, "back_full.png"))
        # full deck, original above V2 for each suit (every card, same order)
        for suit in SUIT_ORDER:
            pair = [(f"{n} - original", load(a.orig, n)) for n, _ in faces if f"_{suit}_" in n] + \
                   [(f"{n} - V2", im) for n, im in faces if f"_{suit}_" in n]
            sheet(pair, 10, 0.4, f"{suit}: original (top row) vs V2 (bottom row), 40%").save(
                os.path.join(out, f"deck_vs_original_{suit}.png"))
    game_sizes(cards, f"In-game sizes on the table colour ({tag}s)").save(os.path.join(out, f"{tag}_game_sizes.png"))
    compare([(n, load(a.orig, n), im) for n, im in cards[:5]], "Original deck vs V2 (sample; full deck: deck_vs_original_<suit>.png)").save(
        os.path.join(out, f"{tag}_vs_original.png"))
    ref = Image.open(a.ref).convert("RGBA")
    rb, rf = ref.crop((40, 25, 740, 1000)), ref.crop((800, 25, 1500, 1000))
    back = next(im for n, im in cards if n == "card_back")
    ace = next((im for n, im in cards if n == "card_bastos_01"), cards[1][1])
    compare([("back", rb, back), ("bastos_01", rf, ace)], "Approved reference vs V2", "reference", "V2").save(
        os.path.join(out, f"{tag}_vs_reference.png"))
    if a.prev:
        prev = [(n, load(a.prev, n)) for n, _ in cards if os.path.exists(os.path.join(a.prev, n + ".png"))]
        cur = dict(cards)
        compare([(n, im, cur[n]) for n, im in prev], "Previous V2 prototypes (rev1) vs refined (rev2)",
                "rev1", "rev2").save(os.path.join(out, f"{tag}_vs_previous.png"))
        prevd = dict(prev)
        rows = [(n, [("original", load(a.orig, n)), ("rev1", prevd[n]), ("rev2", cur[n])]) for n, _ in cards if n in prevd]
        opponent_size(rows, "Opponent size (116 x 174 px): original / rev1 / rev2; below: rev2 zoomed 2x (nearest)").save(
            os.path.join(out, f"{tag}_opponent_116px.png"))
    print("previews written to", out)


if __name__ == "__main__":
    main()
