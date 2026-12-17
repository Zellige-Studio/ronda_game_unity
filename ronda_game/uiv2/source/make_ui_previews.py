#!/usr/bin/env python3
"""Previews for the UI V2 prototypes.

Mockups use the real RectTransform sizes, pixels-per-unit multipliers, tints and child positions
from Lobby.unity / Game.unity and their builders (see cardsv2/documentation/ui_dialog_panel_audit.md),
drawn 1:1 in canvas units (1920x1080 reference). Unity's Sliced / Tiled drawing, Image.color tint and
RectMask2D softness are emulated here. Text and buttons in the mockups stand in for what Unity renders
at runtime; they are NOT part of any sprite.

  python3 make_ui_previews.py --assets <project>/Assets/Zellige/Resources/Zellige/UI --ref <reference image>
"""
import argparse
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
OUT = os.path.join(ROOT, "previews")

SERIF = "/usr/share/fonts/opentype/urw-base35/C059-Bold.otf"
SANS = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
SANS_B = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
# Palette from Assets/Zellige/Scripts/UI/UiKit.cs
GOLD, IVORY, SILVER, INK = (232, 190, 90), (246, 239, 223), (201, 209, 220), (29, 36, 51)
BG = (12, 18, 34)

# 9-slice borders as Unity stores them: (L, B, R, T); ArtImporter.cs Borders table
BORDERS = {"ui_panel": (48, 48, 48, 48), "ui_dialog": (72, 72, 72, 72), "ui_btn_primary": (44, 48, 44, 40),
           "ui_btn_secondary": (44, 48, 44, 40), "ui_score_capsule": (44, 0, 44, 0),
           "ui_dialog_divider": (64, 0, 64, 0)}


def font(path, size):
    return ImageFont.truetype(path, int(round(size)))


def sliced(img, border, size, m=1.0, tint=(1, 1, 1, 1)):
    """Unity Image.Type.Sliced: corners unscaled (border / multiplier), edges and centre stretched."""
    L, B, R, T = border
    W, H = img.size
    w, h = int(round(size[0])), int(round(size[1]))
    sl, sr, st, sb = L / m, R / m, T / m, B / m
    if sl + sr > w:
        f = w / (sl + sr); sl, sr = sl * f, sr * f
    if st + sb > h:
        f = h / (st + sb); st, sb = st * f, sb * f
    xs_s, ys_s = [0, L, W - R, W], [0, T, H - B, H]
    xs_d = [0, round(sl), w - round(sr), w]
    ys_d = [0, round(st), h - round(sb), h]
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for i in range(3):
        for j in range(3):
            sb_ = (xs_s[i], ys_s[j], xs_s[i + 1], ys_s[j + 1])
            db = (xs_d[i], ys_d[j], xs_d[i + 1], ys_d[j + 1])
            if sb_[2] <= sb_[0] or sb_[3] <= sb_[1] or db[2] <= db[0] or db[3] <= db[1]:
                continue
            out.paste(img.crop(sb_).resize((db[2] - db[0], db[3] - db[1]), Image.LANCZOS), db[:2])
    return apply_tint(out, tint)


def tiled(tile, size, m=1.0):
    w, h = int(size[0]), int(size[1])
    t = tile if m == 1 else tile.resize((round(tile.width / m), round(tile.height / m)), Image.LANCZOS)
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for y in range(0, h, t.height):
        for x in range(0, w, t.width):
            out.paste(t, (x, y))
    return out


def soft_mask(img, soft):
    """RectMask2D with softness: alpha fades to 0 over `soft` canvas units at every edge."""
    w, h = img.size
    x = np.minimum(np.arange(w), np.arange(w)[::-1]) / soft
    y = np.minimum(np.arange(h), np.arange(h)[::-1]) / soft
    f = np.clip(np.minimum.outer(y, x), 0, 1)
    a = np.asarray(img).astype(np.float32)
    a[..., 3] *= f
    return Image.fromarray(a.astype(np.uint8), "RGBA")


def apply_tint(img, tint):
    if tint == (1, 1, 1, 1):
        return img
    a = np.asarray(img).astype(np.float32)
    a *= np.array(tint, np.float32)
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGBA")


class Canvas:
    """A RGBA canvas with Unity-style placement: centre-relative positions, y up."""

    def __init__(self, img):
        self.img = img.convert("RGBA")
        self.d = ImageDraw.Draw(self.img)

    def put(self, sprite, cx, cy):
        x, y = int(round(cx - sprite.width / 2)), int(round(cy - sprite.height / 2))
        self.img.alpha_composite(sprite, (x, y)) if x >= 0 and y >= 0 else self._paste_clip(sprite, x, y)

    def _paste_clip(self, sprite, x, y):
        layer = Image.new("RGBA", self.img.size, (0, 0, 0, 0))
        layer.paste(sprite, (x, y), sprite)
        self.img.alpha_composite(layer)

    def text(self, cx, cy, s, size, color, path=SANS_B, spacing=0, anchor="mm"):
        f = font(path, size)
        if spacing:
            widths = [f.getlength(ch) + spacing for ch in s]
            x = cx - (sum(widths) - spacing) / 2 if anchor[0] == "m" else cx
            for ch, wd in zip(s, widths):
                self.d.text((x, cy), ch, font=f, fill=color, anchor="l" + anchor[1])
                x += wd
        else:
            self.d.text((cx, cy), s, font=f, fill=color, anchor=anchor)


class Kit:
    def __init__(self, assets):
        L = lambda p: Image.open(p).convert("RGBA")
        self.cur = {n: L(os.path.join(assets, n + ".png")) for n in
                    ["ui_panel", "ui_dialog", "ui_btn_primary", "ui_btn_secondary", "ui_score_capsule",
                     "avatar_01", "avatar_02", "frame_avatar", "bg_table_main", "illus_victory"]}
        self.v2 = {"ui_panel": L(os.path.join(ROOT, "panel", "ui_panel.png")),
                   "ui_dialog": L(os.path.join(ROOT, "dialog", "ui_dialog.png")),
                   "pattern": L(os.path.join(ROOT, "panel", "ui_pattern_zellige.png")),
                   "crest": L(os.path.join(ROOT, "dialog", "ui_dialog_crest.png")),
                   "divider": L(os.path.join(ROOT, "dialog", "ui_dialog_divider.png"))}

    def frame(self, which, name, size, m=1.0, tint=(1, 1, 1, 1)):
        src = self.cur[name] if which == "current" else self.v2[name]
        return sliced(src, BORDERS[name], size, m, tint)

    def button(self, size, primary, label):
        name = "ui_btn_primary" if primary else "ui_btn_secondary"
        img = sliced(self.cur[name], BORDERS[name], size, 1.3)
        c = Canvas(img)
        c.text(size[0] / 2, size[1] / 2 - 3, label, size[1] * .36, INK if primary else IVORY, SANS_B, spacing=6)
        return c.img

    def backdrop(self, w, h, dim=0.0):
        t = self.cur["bg_table_main"]
        k = max(w / t.width, h / t.height, 1.0)          # cover, never shrink the art
        if k > 1:
            t = t.resize((round(t.width * k), round(t.height * k)), Image.LANCZOS)
        x0, y0 = (t.width - w) // 2, (t.height - h) // 2
        img = t.crop((x0, y0, x0 + w, y0 + h)).convert("RGBA")
        if dim:
            img.alpha_composite(Image.new("RGBA", img.size, (5, 10, 26, int(255 * dim))))
        return img


# ------------------------------------------------------------------ builders mirrored from the C# code
def panel_layers(kit, which, size, m, tint=(1, 1, 1, 1), pattern=False):
    """Frame (+ optional zellige layer inside a soft RectMask2D, inset to clear the corner jewels)."""
    img = kit.frame(which, "ui_panel", size, m, tint)
    if pattern and which == "v2":
        inset = 9 / m * 1.4
        w, h = int(size[0] - 2 * inset), int(size[1] - 2 * inset)
        pat = soft_mask(tiled(kit.v2["pattern"], (w, h)), 26)
        pat = apply_tint(pat, tint)
        img.alpha_composite(pat, (int(inset), int(inset - 1)))
    return img


def hud_panel(kit, which, pattern, seat=0):
    size = (425, 132)
    c = Canvas(panel_layers(kit, which, size, 1.4, pattern=pattern))
    W, H = size
    ax, ay = W / 2 - 142, H / 2
    av = kit.cur["avatar_01" if seat == 0 else "avatar_02"].resize((92, 92), Image.LANCZOS)
    m = Image.new("L", (92, 92), 0)
    ImageDraw.Draw(m).ellipse([0, 0, 91, 91], fill=255)
    av.putalpha(Image.fromarray(np.minimum(np.asarray(av)[..., 3], np.asarray(m))))
    c.put(av, ax, ay)
    c.put(kit.cur["frame_avatar"].resize((116, 116), Image.LANCZOS), ax, ay)
    c.text(W / 2 + 4 - 75, H / 2 - 18, "You" if seat == 0 else "Nadia", 38, IVORY, SANS_B, anchor="lm")
    c.text(W / 2 + 4 - 75, H / 2 + 26, "PLAYER" if seat == 0 else "COMPUTER", 19, SILVER, SANS, spacing=8, anchor="lm")
    cc = Canvas(sliced(kit.cur["ui_score_capsule"], BORDERS["ui_score_capsule"], (106, 50)))
    cc.text(53, 24, "12", 32, GOLD, SANS_B)
    cap = cc.img
    c.put(cap, W / 2 + 136, H / 2 - 8)
    c.text(W / 2 + 136, H / 2 + 36, "CAPTURED", 14, SILVER, SANS, spacing=4)
    return c.img


def scoreboard(kit, which, pattern):
    size = (330, 220)
    c = Canvas(panel_layers(kit, which, size, 1.4, pattern=pattern))
    W, H = size
    c.text(W / 2, H / 2 - 80, "SCORE", 22, SILVER, SANS_B, spacing=12)
    c.d.rectangle([W / 2 - 130, H / 2 - 61, W / 2 + 130, H / 2 - 59], fill=SILVER + (90,))
    for name, y, s in [("You", 20, "27"), ("Nadia", -40, "19")]:
        c.text(W / 2 - 55 - 90, H / 2 - y, name, 30, IVORY, SANS_B, anchor="lm")
        cc = Canvas(sliced(kit.cur["ui_score_capsule"], BORDERS["ui_score_capsule"], (100, 50)))
        cc.text(50, 24, s, 34, GOLD, SANS_B)
        cap = cc.img
        c.put(cap, W / 2 + 88, H / 2 - y)
    c.text(W / 2, H / 2 + 86, "First to 41", 20, SILVER, SANS)
    return c.img


def mode_card(kit, which, pattern, playable=True):
    size = (460, 500)
    tint = (1, 1, 1, 1) if playable else (.72, .75, .82, .85)
    c = Canvas(panel_layers(kit, which, size, 1.2, tint, pattern))
    W, H = size
    c.text(W / 2, H / 2 - 180, "VS COMPUTER" if playable else "ONLINE 2 VS 2", 46, GOLD if playable else SILVER, SERIF)
    c.text(W / 2, H / 2 - 122, "Play a quick match" if playable else "Coming soon", 27, IVORY, SANS)
    c.d.ellipse([W / 2 - 80, H / 2 - 60, W / 2 + 80, H / 2 + 100], outline=SILVER + (90,), width=3)
    c.put(kit.button((360, 96), playable, "PLAY" if playable else "SOON"), W / 2, H / 2 + 178)
    return c.img


def dialog(kit, which, size, kind="confirm", full=False):
    """Confirm / Quit (760x420), Result (820x600), Online (1040x720) with the builders' child layout."""
    w, h = size
    pad_top = 60 if full and kind != "result" else 0
    canvas = Image.new("RGBA", (w, h + pad_top), (0, 0, 0, 0))
    frame = kit.frame(which, "ui_dialog", size)
    if full and which == "v2":
        pat = soft_mask(tiled(kit.v2["pattern"], (w - 40, h - 40)), 40)
        frame.alpha_composite(pat, (20, 19))
    canvas.alpha_composite(frame, (0, pad_top))
    c = Canvas(canvas)
    X, Y = w / 2, pad_top + h / 2
    if full and which == "v2" and kind != "result":
        crest = kit.v2["crest"]
        c.put(crest, X, pad_top + 10 + 1.5 - 0)          # crest row 56 (its centre) on the rim
    if kind == "confirm":
        c.text(X, Y - 110, "Leave the match?", 56, GOLD, SERIF)
        c.text(X, Y - 20, "Your progress in this round will be lost.", 30, IVORY, SANS)
        if full and which == "v2":
            c.put(sliced(kit.v2["divider"], BORDERS["ui_dialog_divider"], (520, 24)), X, Y - 64)
        c.put(kit.button((260, 88), False, "CANCEL"), X - 150, Y + 110)
        c.put(kit.button((260, 88), True, "LEAVE"), X + 150, Y + 110)
    elif kind == "result":
        ill = kit.cur["illus_victory"].resize((416, 260), Image.LANCZOS)
        c.put(ill, X, Y - 135)
        c.text(X, Y + 40, "VICTORY", 88, GOLD, SERIF, spacing=6)
        c.text(X, Y + 115, "You 41   –   30 Nadia", 40, IVORY, SANS)
        c.put(kit.button((360, 96), True, "PLAY AGAIN"), X, Y + 205)
    return c.img


# ------------------------------------------------------------------ sheets
def label(d, xy, s, size=18, fill=(225, 230, 240)):
    d.text(xy, s, font=font(SANS, size), fill=fill)


def sheet(rows, title, col_titles, bg=None, gap=36, pad=36):
    """rows: list of (row title, [images]) drawn in columns."""
    cols = len(col_titles)
    colw = [max(r[1][i].width for r in rows) for i in range(cols)]
    rowh = [max(im.height for im in r[1]) for r in rows]
    W = pad * 2 + sum(colw) + gap * (cols - 1)
    H = 90 + sum(h + 60 for h in rowh) + pad
    img = bg(W, H) if bg else Image.new("RGBA", (W, H), BG + (255,))
    d = ImageDraw.Draw(img)
    d.rectangle([0, 0, W, 88], fill=BG + (235,))
    label(d, (pad, 20), title, 26)
    x = pad
    for i, t in enumerate(col_titles):
        label(d, (x, 62), t, 18, (240, 214, 140))
        x += colw[i] + gap
    y = 96
    for (rt, ims), rh in zip(rows, rowh):
        label(d, (pad, y), rt, 15, (190, 200, 220))
        x = pad
        for i, im in enumerate(ims):
            img.alpha_composite(im, (x + (colw[i] - im.width) // 2, y + 26))
            x += colw[i] + gap
        y += rh + 60
    return img.convert("RGB")


def guides(img, border, zoom, title):
    """Sprite zoomed (nearest) on a checkerboard with its 9-slice guides."""
    L, B, R, T = border
    w, h = img.width * zoom, img.height * zoom
    cb = Image.new("RGBA", (w, h))
    dc = ImageDraw.Draw(cb)
    for yy in range(0, h, 16):
        for xx in range(0, w, 16):
            dc.rectangle([xx, yy, xx + 15, yy + 15], fill=(70, 74, 86) if (xx // 16 + yy // 16) % 2 else (96, 100, 112))
    cb.alpha_composite(img.resize((w, h), Image.NEAREST))
    out = Image.new("RGBA", (w, h + 34), BG + (255,))
    out.alpha_composite(cb, (0, 34))
    d = ImageDraw.Draw(out)
    label(d, (0, 6), title, 15)
    for x in ([L, img.width - R] if L or R else []):
        d.line([(x * zoom, 34), (x * zoom, h + 34)], fill=(255, 80, 200), width=1)
    for y in ([T, img.height - B] if T or B else []):
        d.line([(0, 34 + y * zoom), (w, 34 + y * zoom)], fill=(255, 80, 200), width=1)
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--assets", required=True, help="Assets/Zellige/Resources/Zellige/UI (read only)")
    ap.add_argument("--ref", required=True)
    a = ap.parse_args()
    os.makedirs(OUT, exist_ok=True)
    kit = Kit(a.assets)
    table = lambda w, h: kit.backdrop(w, h)

    # 1. sprites with 9-slice guides and transparency
    s = [guides(kit.v2["ui_panel"], BORDERS["ui_panel"], 3, "ui_panel 160x160 - border 48 (pink = slice lines)"),
         guides(kit.v2["ui_dialog"], BORDERS["ui_dialog"], 2, "ui_dialog 256x256 - border 72"),
         guides(kit.v2["crest"], (0, 0, 0, 0), 2, "ui_dialog_crest 240x112 - Simple"),
         guides(kit.v2["pattern"], (0, 0, 0, 0), 3, "ui_pattern_zellige 120x120 - Tiled (seamless)")]
    dv = guides(kit.v2["divider"], BORDERS["ui_dialog_divider"], 2, "ui_dialog_divider 480x24 - Sliced L/R 64")
    W = sum(i.width for i in s) + 40 * (len(s) + 1)
    H = max(i.height for i in s) + dv.height + 130
    img = Image.new("RGBA", (max(W, dv.width + 80), H), BG + (255,))
    label(ImageDraw.Draw(img), (40, 16), "UI V2 prototype sprites (checkerboard = transparent)", 24)
    x = 40
    for i in s:
        img.alpha_composite(i, (x, 60)); x += i.width + 40
    img.alpha_composite(dv, (40, 60 + max(i.height for i in s) + 30))
    img.convert("RGB").save(os.path.join(OUT, "prototype_sprites.png"))

    # 2. panel in its real uses: current vs V2 drop-in vs V2 + zellige layer
    cols = ["Current ui_panel", "V2 frame (drop-in, no code change)", "V2 frame + zellige layer (builder change)"]
    rows = [("HUD player panel 425x132, multiplier 1.4", [hud_panel(kit, "current", False), hud_panel(kit, "v2", False), hud_panel(kit, "v2", True)]),
            ("Scoreboard 330x220, multiplier 1.4", [scoreboard(kit, "current", False), scoreboard(kit, "v2", False), scoreboard(kit, "v2", True)]),
            ("Lobby mode card 460x500, multiplier 1.2", [mode_card(kit, "current", False), mode_card(kit, "v2", False), mode_card(kit, "v2", True)]),
            ("Lobby mode card, disabled tint (0.72, 0.75, 0.82, 0.85)", [mode_card(kit, "current", False, False), mode_card(kit, "v2", False, False), mode_card(kit, "v2", True, False)])]
    sheet(rows, "Prototype A - UI Panel in context (1:1 canvas units, Unity 9-slice emulated)", cols, table).save(
        os.path.join(OUT, "prototype_panel_in_context.png"))

    # 3. dialog in context
    cols = ["Current ui_dialog", "V2 frame (drop-in)", "V2 kit: frame + crest + divider + zellige layer"]
    dim = lambda w, h: kit.backdrop(w, h, .75)
    rows = [("Confirm / Leave / Quit dialog 760x420", [dialog(kit, "current", (760, 420)), dialog(kit, "v2", (760, 420)),
                                                        dialog(kit, "v2", (760, 420), full=True)])]
    sheet(rows, "Prototype B - UI Dialog in context (overlay dim 75%, text and buttons are Unity's, not baked)", cols, dim).save(
        os.path.join(OUT, "prototype_dialog_in_context.png"))
    rows = [("Result dialog 820x600 (illustration is the crest here; no top medallion)",
             [dialog(kit, "current", (820, 600), "result"), dialog(kit, "v2", (820, 600), "result"),
              dialog(kit, "v2", (820, 600), "result", full=True)])]
    sheet(rows, "Prototype B - Result dialog", cols, dim).save(os.path.join(OUT, "prototype_dialog_result.png"))

    # 4. stretch test: frames only, at every size they are used at (and extremes)
    panel_sizes = [((425, 132), 1.4), ((330, 220), 1.4), ((460, 500), 1.2), ((900, 160), 1.0), ((180, 420), 1.0), ((700, 300), .6)]
    dialog_sizes = [(760, 420), (820, 600), (1040, 720), (480, 640), (1200, 300)]
    tiles = [(f"panel {w}x{h} x{m}", kit.frame("v2", "ui_panel", (w, h), m)) for (w, h), m in panel_sizes] + \
            [(f"dialog {w}x{h}", kit.frame("v2", "ui_dialog", (w, h))) for (w, h) in dialog_sizes]
    W = 1900
    x, y, rowh = 30, 70, 0
    pos = []
    for t, im in tiles:
        if x + im.width > W - 30:
            x, y, rowh = 30, y + rowh + 50, 0
        pos.append((t, im, x, y)); x += im.width + 30; rowh = max(rowh, im.height)
    img = kit.backdrop(W, y + rowh + 40)
    d = ImageDraw.Draw(img)
    d.rectangle([0, 0, W, 56], fill=BG + (235,))
    label(d, (30, 20), "Stretch test - V2 frames only, Sliced at each size (corners never scale; edges only carry straight rules)", 22)
    for t, im, x, y in pos:
        img.alpha_composite(im, (x, y)); label(d, (x, y - 22), t, 15)
    img.convert("RGB").save(os.path.join(OUT, "prototype_stretch_test.png"))

    # 5. reference vs V2
    ref = Image.open(a.ref).convert("RGBA")
    rp, rd = ref.crop((95, 95, 1000, 390)), ref.crop((125, 455, 985, 955))
    vp = Image.new("RGBA", rp.size, (0, 0, 0, 0))
    vp.alpha_composite(panel_layers(kit, "v2", rp.size, .6, pattern=True))
    vd = dialog(kit, "v2", (rd.width, rd.height - 60), full=True)
    rows = [("UI Panel", [rp, vp]), ("UI Dialog (V2 at the same size; text and buttons are Unity's)", [rd, vd])]
    sheet(rows, "Approved reference vs V2 prototypes", ["Reference (ui_dialag_&panel)", "V2"],
          lambda w, h: Image.new("RGBA", (w, h), (11, 34, 84, 255))).save(os.path.join(OUT, "prototype_vs_reference.png"))
    print("previews written to", OUT)


if __name__ == "__main__":
    main()
