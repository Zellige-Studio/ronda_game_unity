#!/usr/bin/env python3
"""Zellige UI V2 - Royal Blue / Moroccan Night Edition: panel and dialog prototypes.

Deterministic vector artwork (pycairo). Each asset is drawn once by a function in sprite pixels,
rendered at 4x and downsampled (Lanczos) to its final size, and exported to SVG from the same code.

Drop-in frames (keep the size, 9-slice border and visible body box of the sprites they would replace):
  panel/ui_panel.png      160x160, border 48 on all sides  (Assets/.../UI/ui_panel.png)
  dialog/ui_dialog.png    256x256, border 72 on all sides  (Assets/.../UI/ui_dialog.png)
Companion layers (new sprites; need a builder change to appear in the game):
  panel/ui_pattern_zellige.png   120x120 seamless zellige tile, Image.Type.Tiled
  dialog/ui_dialog_crest.png     240x112 top medallion, Simple + preserveAspect
  dialog/ui_dialog_divider.png   480x24 title / action-row divider, Sliced, border L/R 64

9-slice rule followed by the frames: ornaments only in the four corner squares; edge slices carry
only straight rules (identical along the stretch direction); the centre is a plain vertical gradient.

  python3 gen_ui_v2.py            # PNGs + SVGs
"""
import argparse
import math
import os

import cairo
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)

# Same tokens as cardsv2/source/gen_cards_v2.py (UI-Design/Specifications/01_visual_identity.md)
PAL = {
    "navy_deep": "#081226", "navy": "#0E1F42", "navy_mid": "#143060",
    "royal": "#1E4A94", "royal_light": "#2F66C0",
    "gold_hi": "#F3D584", "gold": "#D6A93F", "gold_dark": "#9A7422", "gold_ink": "#5E4510",
}
UI = {
    "body_top": "#12306B",    # royal night, a step lighter than the cards' navy_mid
    "body_bot": "#0A1D46",
    "band": "#06122C",        # dark band between the gold rim and the inner rule
    "line": "#5F8BDA",        # light strapwork of the zellige tile
    "hi": "#86A7E8",          # faint inner highlight
    "shadow": "#02060F",
}

# Shared frame constants (sprite px): identical in panel and dialog so both read as one family.
RIM = 2.6           # outer gold rim
RULE = 1.2          # inner gold rule
RULE_INSET = 7.0    # body edge -> inner rule centre

SPECS = {
    # size, visible body box (x0, y0, x1, y1) and corner radius kept from the current sprites
    "panel": dict(size=(160, 160), box=(10, 8, 150, 148), radius=24, border=48,
                  alpha=(.93, .95), shadow=(8, 4, 130), medal_r=11.5, medal_off=15.0, lz_gap=4.5),
    "dialog": dict(size=(256, 256), box=(12, 10, 244, 244), radius=28, border=72,
                   alpha=(.97, .985), shadow=(10, 6, 150), medal_r=19.0, medal_off=23.0, lz_gap=6.5),
}
CREST = (240, 112)
CREST_RIM_Y = 56.0       # crest row that must sit on the dialog's gold rim
DIVIDER = (480, 24)
DIVIDER_BORDER = 64
TILE = 120
INNER8 = math.cos(math.pi / 4) / math.cos(math.pi / 8)
_BUFS = []


# ------------------------------------------------------------------ helpers
def hexc(h, a=1.0):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)) + (a,)


def src(ctx, h, a=1.0):
    ctx.set_source_rgba(*hexc(h, a))


def rrect(ctx, x, y, w, h, r):
    r = max(0.0, min(r, w / 2, h / 2))
    ctx.new_sub_path()
    ctx.arc(x + w - r, y + r, r, -math.pi / 2, 0)
    ctx.arc(x + w - r, y + h - r, r, 0, math.pi / 2)
    ctx.arc(x + r, y + h - r, r, math.pi / 2, math.pi)
    ctx.arc(x + r, y + r, r, math.pi, 3 * math.pi / 2)
    ctx.close_path()


def inset_rrect(ctx, box, radius, d):
    x0, y0, x1, y1 = box
    rrect(ctx, x0 + d, y0 + d, x1 - x0 - 2 * d, y1 - y0 - 2 * d, radius - d)


def poly(ctx, pts):
    ctx.move_to(*pts[0])
    for p in pts[1:]:
        ctx.line_to(*p)
    ctx.close_path()


def star8_pts(cx, cy, R, rot=0.0, inner=INNER8):
    return [(cx + (R if i % 2 == 0 else R * inner) * math.cos(math.radians(rot) + i * math.pi / 8),
             cy + (R if i % 2 == 0 else R * inner) * math.sin(math.radians(rot) + i * math.pi / 8))
            for i in range(16)]


def lin(x0, y0, x1, y1, stops):
    g = cairo.LinearGradient(x0, y0, x1, y1)
    for off, col, *a in stops:
        g.add_color_stop_rgba(off, *hexc(col, a[0] if a else 1.0))
    return g


def rad(cx, cy, r0, r1, stops):
    g = cairo.RadialGradient(cx, cy, r0, cx, cy, r1)
    for off, col, *a in stops:
        g.add_color_stop_rgba(off, *hexc(col, a[0] if a else 1.0))
    return g


def gold_v(y0, y1):
    return lin(0, y0, 0, y1, [(0, PAL["gold_hi"]), (.45, PAL["gold"]), (1, PAL["gold_dark"])])


def fill_stroke(ctx, fill, edge, lw):
    ctx.set_source(fill) if isinstance(fill, cairo.Pattern) else src(ctx, fill)
    ctx.fill_preserve()
    src(ctx, edge)
    ctx.set_line_width(lw)
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.stroke()


def lozenge(ctx, cx, cy, rx, ry=None, fill=None, edge=PAL["gold_ink"], lw=.6):
    ry = rx * 1.35 if ry is None else ry
    poly(ctx, [(cx, cy - ry), (cx + rx, cy), (cx, cy + ry), (cx - rx, cy)])
    fill_stroke(ctx, fill or gold_v(cy - ry, cy + ry), edge, lw)


def paint_shadow(ctx, size, box, radius, shadow, ss):
    """Soft drop shadow as an embedded raster (cairo has no blur). Lives in the transparent margin."""
    blur, dy, alpha = shadow
    w, h = size
    m = Image.new("L", (w * ss, h * ss), 0)
    x0, y0, x1, y1 = box
    ImageDraw.Draw(m).rounded_rectangle([x0 * ss, (y0 + dy) * ss, x1 * ss, (y1 + dy) * ss], radius=radius * ss, fill=255)
    m = np.asarray(m.filter(ImageFilter.GaussianBlur(blur * ss * .5)), np.float32) / 255 * (alpha / 255)
    r, g, b, _ = hexc(UI["shadow"])
    buf = np.zeros((h * ss, w * ss, 4), np.uint8)       # cairo ARGB32 = premultiplied BGRA
    buf[..., 0], buf[..., 1], buf[..., 2] = (m * b * 255), (m * g * 255), (m * r * 255)
    buf[..., 3] = m * 255
    buf = np.ascontiguousarray(buf)
    _BUFS.append(buf)
    surf = cairo.ImageSurface.create_for_data(memoryview(buf), cairo.FORMAT_ARGB32, w * ss, h * ss)
    _BUFS.append(surf)
    ctx.save()
    ctx.scale(1 / ss, 1 / ss)
    ctx.set_source_surface(surf, 0, 0)
    ctx.paint()
    ctx.restore()


# ------------------------------------------------------------------ shared ornaments
def corner_medallion(ctx, cx, cy, R):
    """Small zellige jewel: the cards' corner rosette (16-point, two octagrams) in a gold ring."""
    ctx.arc(cx, cy, R + 2.4, 0, 2 * math.pi)          # dark halo: the frame rules stop at the jewel
    src(ctx, UI["band"])
    ctx.fill()
    ctx.arc(cx, cy, R, 0, 2 * math.pi)
    ctx.set_source(rad(cx, cy, 0, R, [(0, PAL["navy_mid"]), (1, PAL["navy_deep"])]))
    ctx.fill_preserve()
    src(ctx, PAL["gold_ink"])
    ctx.set_line_width(max(1.9, R * .17))
    ctx.stroke()
    ctx.arc(cx, cy, R, 0, 2 * math.pi)
    ctx.set_source(gold_v(cy - R, cy + R))
    ctx.set_line_width(max(1.3, R * .12))
    ctx.stroke()
    for rot in (22.5, 0):
        poly(ctx, star8_pts(cx, cy, R * .74, rot))
        fill_stroke(ctx, gold_v(cy - R * .74, cy + R * .74), PAL["gold_ink"], max(.45, R * .035))
    poly(ctx, star8_pts(cx, cy, R * .33, 22.5))
    fill_stroke(ctx, PAL["royal"], PAL["gold_ink"], max(.4, R * .03))
    ctx.arc(cx, cy, R * .1, 0, 2 * math.pi)
    src(ctx, PAL["gold_hi"])
    ctx.fill()


def big_medallion(ctx, cx, cy, R):
    """The card back's central medallion, scaled: ring, 16-point rosette, navy star, khatam."""
    ctx.arc(cx, cy, R, 0, 2 * math.pi)
    fill_stroke(ctx, rad(cx, cy, 0, R, [(0, PAL["navy_mid"]), (1, PAL["navy_deep"])]), PAL["gold_ink"], R * .09)
    ctx.arc(cx, cy, R, 0, 2 * math.pi)
    ctx.set_source(gold_v(cy - R, cy + R))
    ctx.set_line_width(R * .065)
    ctx.stroke()
    ctx.arc(cx, cy, R * .88, 0, 2 * math.pi)
    src(ctx, PAL["gold"], .9)
    ctx.set_line_width(R * .025)
    ctx.stroke()
    rr = R * .70
    poly(ctx, star8_pts(cx, cy, rr, 22.5))
    fill_stroke(ctx, gold_v(cy - rr, cy + rr), PAL["gold_ink"], R * .022)
    poly(ctx, star8_pts(cx, cy, rr, 0))
    fill_stroke(ctx, lin(0, cy - rr, 0, cy + rr, [(0, "#FBE7A8"), (.5, PAL["gold"]), (1, "#B8892C")]),
                PAL["gold_ink"], R * .022)
    poly(ctx, star8_pts(cx, cy, R * .44, 22.5))
    fill_stroke(ctx, rad(cx, cy, 0, R * .44, [(0, PAL["royal"]), (1, PAL["navy"])]), PAL["gold_ink"], R * .02)
    poly(ctx, star8_pts(cx, cy, R * .28, 0))
    fill_stroke(ctx, gold_v(cy - R * .28, cy + R * .28), PAL["gold_ink"], R * .018)
    ctx.arc(cx, cy, R * .08, 0, 2 * math.pi)
    fill_stroke(ctx, PAL["royal"], PAL["gold_ink"], R * .015)


# ------------------------------------------------------------------ frames (drop-in 9-slice sprites)
def draw_frame(ctx, kind, ss=4):
    s = SPECS[kind]
    W, H = s["size"]
    box, r = s["box"], s["radius"]
    x0, y0, x1, y1 = box
    paint_shadow(ctx, s["size"], box, r, s["shadow"], ss)

    # body: royal-night vertical gradient, slightly translucent like the current sprites
    a0, a1 = s["alpha"]
    inset_rrect(ctx, box, r, 0)
    ctx.set_source(lin(0, y0, 0, y1, [(0, UI["body_top"], a0), (1, UI["body_bot"], a1)]))
    ctx.fill()
    # dark frame band between the rim and the inner rule (even-odd ring)
    ctx.set_fill_rule(cairo.FILL_RULE_EVEN_ODD)
    inset_rrect(ctx, box, r, 0)
    inset_rrect(ctx, box, r, RULE_INSET)
    src(ctx, UI["band"], .55)
    ctx.fill()
    ctx.set_fill_rule(cairo.FILL_RULE_WINDING)
    # quiet depth inside the inner rule: a few fading dark rings (straight along every edge)
    for i in range(6):
        inset_rrect(ctx, box, r, RULE_INSET + 1.2 + i * 1.1)
        src(ctx, UI["band"], .16 * (1 - i / 6))
        ctx.set_line_width(1.2)
        ctx.stroke()
    inset_rrect(ctx, box, r, RULE_INSET + 1.9)
    src(ctx, UI["hi"], .10)
    ctx.set_line_width(.7)
    ctx.stroke()
    # inner gold rule
    inset_rrect(ctx, box, r, RULE_INSET)
    src(ctx, PAL["gold"], .9)
    ctx.set_line_width(RULE)
    ctx.stroke()
    # outer gold rim with an ink hairline outside and a light hairline inside
    inset_rrect(ctx, box, r, .35)
    src(ctx, PAL["gold_ink"], .9)
    ctx.set_line_width(.7)
    ctx.stroke()
    inset_rrect(ctx, box, r, RIM / 2 + .2)
    ctx.set_source(gold_v(y0, y1))
    ctx.set_line_width(RIM)
    ctx.stroke()
    inset_rrect(ctx, box, r, RIM + .7)
    src(ctx, PAL["gold_hi"], .28)
    ctx.set_line_width(.5)
    ctx.stroke()

    # corner jewels and the small lozenges that close the inner rule beside them (corner squares only)
    R, off = s["medal_r"], s["medal_off"]
    lz = R * .21
    for sx, sy in [(1, 1), (-1, 1), (1, -1), (-1, -1)]:
        cx = x0 + off if sx > 0 else x1 - off
        cy = y0 + off if sy > 0 else y1 - off
        ry = y0 + RULE_INSET if sy > 0 else y1 - RULE_INSET
        rx = x0 + RULE_INSET if sx > 0 else x1 - RULE_INSET
        gap = s["lz_gap"]
        lozenge(ctx, cx + sx * (R + gap), ry, lz * 1.35, lz, lw=.45)
        lozenge(ctx, rx, cy + sy * (R + gap), lz, lz * 1.35, lw=.45)
        corner_medallion(ctx, cx, cy, R)


# ------------------------------------------------------------------ companion layers
def draw_pattern(ctx, ss=4):
    """Seamless star-and-cross zellige tile (the card back's lattice, pitch 60), low contrast, transparent."""
    P = 60.0
    ctx.rectangle(0, 0, TILE, TILE)
    ctx.clip()
    nodes = [(i * P, j * P) for i in range(-1, 4) for j in range(-1, 4)]
    for (x, y) in nodes:
        poly(ctx, star8_pts(x, y, P / 2 - .8))
        src(ctx, "#1B3F86", .16)
        ctx.fill()
    for width, col, a in [(3.6, UI["band"], .22), (1.5, UI["line"], .20)]:
        for (x, y) in nodes:
            poly(ctx, star8_pts(x, y, P / 2 - .8))
            src(ctx, col, a)
            ctx.set_line_width(width)
            ctx.set_line_join(cairo.LINE_JOIN_MITER)
            ctx.stroke()
    for (x, y) in nodes:
        poly(ctx, star8_pts(x, y, 8.5, 22.5))
        src(ctx, UI["line"], .10)
        ctx.fill()


def draw_crest(ctx, ss=4):
    """Top medallion for dialogs: sits on the dialog's top rim (row CREST_RIM_Y), mostly above it."""
    W, _ = CREST
    cx, cy, R = W / 2, CREST_RIM_Y, 40.0
    # shoulders: tapered gold bars along the rim, ending in lozenge finials
    for sgn in (-1, 1):
        xa, xb = cx + sgn * (R + 2), cx + sgn * 92
        poly(ctx, [(xa, cy - 6.5), (xb, cy - 2.4), (xb, cy + 2.4), (xa, cy + 6.5)])
        fill_stroke(ctx, UI["band"], PAL["gold_ink"], .8)
        poly(ctx, [(xa, cy - 6.5), (xb, cy - 2.4), (xb, cy + 2.4), (xa, cy + 6.5)])
        ctx.set_source(gold_v(cy - 6.5, cy + 6.5))
        ctx.set_line_width(1.6)
        ctx.stroke()
        lozenge(ctx, xa + sgn * 14, cy, 2.6, 3.4, lw=.45)
        lozenge(ctx, xa + sgn * 28, cy, 2.2, 2.9, lw=.45)
        lozenge(ctx, cx + sgn * 100, cy, 6.0, 8.0, lw=.8)
        ctx.arc(cx + sgn * 111, cy, 1.9, 0, 2 * math.pi)
        src(ctx, PAL["gold"])
        ctx.fill()
    # six lozenge rays (none along the shoulders)
    for deg in (-135, -90, -45, 45, 90, 135):
        a = math.radians(deg)
        ux, uy = math.cos(a), math.sin(a)
        rr, ln, wd = R + 8.5, 6.5, 3.2
        px, py = cx + rr * ux, cy + rr * uy
        poly(ctx, [(px - ln * ux, py - ln * uy), (px - wd * uy, py + wd * ux),
                   (px + ln * ux, py + ln * uy), (px + wd * uy, py - wd * ux)])
        fill_stroke(ctx, PAL["gold"], PAL["gold_ink"], .55)
    ctx.arc(cx, cy, R + 2.6, 0, 2 * math.pi)
    src(ctx, UI["band"])
    ctx.fill()
    big_medallion(ctx, cx, cy, R)


def draw_divider(ctx, ss=4):
    """Horizontal rule with lozenge finials. Sliced L/R 64: the middle is a constant line."""
    W, H = DIVIDER
    y = H / 2
    for sgn, x0 in ((1, 0.0), (-1, float(W))):
        lozenge(ctx, x0 + sgn * 16, y, 5.2, 7.0, lw=.6)
        lozenge(ctx, x0 + sgn * 29, y, 2.2, 3.0, lw=.4)
        ctx.arc(x0 + sgn * 5.5, y, 1.7, 0, 2 * math.pi)
        src(ctx, PAL["gold"])
        ctx.fill()
    xa, xb = 35.0, W - 35.0
    g = lin(xa, 0, xb, 0, [(0, PAL["gold"], 0), (27 / (xb - xa), PAL["gold"], .9),
                           (1 - 27 / (xb - xa), PAL["gold"], .9), (1, PAL["gold"], 0)])
    ctx.rectangle(xa, y - .65, xb - xa, 1.3)
    ctx.set_source(g)
    ctx.fill()
    g = lin(xa, 0, xb, 0, [(0, PAL["gold"], 0), (24 / (xb - xa), PAL["gold"], .35),
                           (1 - 24 / (xb - xa), PAL["gold"], .35), (1, PAL["gold"], 0)])
    ctx.rectangle(xa, y + 3.2, xb - xa, .6)
    ctx.set_source(g)
    ctx.fill()


ASSETS = {
    # name: (folder, size, draw function)
    "ui_panel": ("panel", SPECS["panel"]["size"], lambda c, ss: draw_frame(c, "panel", ss)),
    "ui_pattern_zellige": ("panel", (TILE, TILE), draw_pattern),
    "ui_dialog": ("dialog", SPECS["dialog"]["size"], lambda c, ss: draw_frame(c, "dialog", ss)),
    "ui_dialog_crest": ("dialog", CREST, draw_crest),
    "ui_dialog_divider": ("dialog", DIVIDER, draw_divider),
}


# ------------------------------------------------------------------ output
def render_png(draw, size, path, ss=4):
    W, H = size
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, W * ss, H * ss)
    ctx = cairo.Context(surf)
    ctx.scale(ss, ss)
    draw(ctx, ss)
    surf.flush()
    big = Image.frombuffer("RGBA", (W * ss, H * ss), bytes(surf.get_data()), "raw", "BGRa", surf.get_stride())
    big.resize((W, H), Image.LANCZOS).save(path, optimize=True)


def render_svg(draw, size, path):
    W, H = size
    surf = cairo.SVGSurface(path, W, H)
    surf.set_document_unit(cairo.SVGUnit.PX)
    ctx = cairo.Context(surf)
    draw(ctx, 2)
    surf.finish()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--ss", type=int, default=4)
    a = ap.parse_args()
    os.makedirs(os.path.join(HERE, "svg"), exist_ok=True)
    for name, (folder, size, fn) in ASSETS.items():
        os.makedirs(os.path.join(ROOT, folder), exist_ok=True)
        render_png(fn, size, os.path.join(ROOT, folder, name + ".png"), a.ss)
        render_svg(fn, size, os.path.join(HERE, "svg", name + ".svg"))
    print("wrote", ", ".join(ASSETS))


if __name__ == "__main__":
    main()
