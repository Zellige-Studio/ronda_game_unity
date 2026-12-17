"""Zellige Cards V2 - Royal Blue / Moroccan Night Edition.

Deterministic vector generator for the 41-card Zellige deck (1 back + 40 faces).
Every card is drawn from data (suit, rank) with one shared template; nothing is drawn by hand
per card and no AI imagery is used for ranks, suits or ornaments.

The same drawing code writes:
  * PNG  - rendered at 4x with cairo, downsampled (Lanczos) to exactly 360 x 540, RGBA,
           with the same 26 px rounded-corner transparency as the original deck.
  * SVG  - editable vector source (cairo SVG surface; the parchment grain is embedded as an image).

Usage (from anywhere):
  python3 gen_cards_v2.py --prototypes          # back + 4 review faces -> previews/prototypes
  python3 gen_cards_v2.py --all                 # back + 40 faces -> back/ and faces/
  python3 gen_cards_v2.py --card copas 5        # one face
Options: --svg (also write SVG sources), --ss 4 (supersampling)

Requires: pycairo, Pillow, numpy, and the C059 Bold font (URW base35, installed via fontconfig).
"""
import argparse
import io
import math
import os

import cairo
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)  # cardsv2/

W, H = 360, 540          # final card size (px)
CORNER = 26.0            # corner radius, same as the original deck
NUMERAL_FONT = "C059"    # URW C059 Bold (Century Schoolbook design), rasterised into the art only

# ------------------------------------------------------------------ palette (UI-Design spec tokens)
PAL = {
    "navy_deep": "#081226", "navy": "#0E1F42", "navy_mid": "#143060",
    "royal": "#1E4A94", "royal_light": "#2F66C0",
    "silver_hi": "#EEF2F7", "silver": "#C3CCD9", "silver_mid": "#8E9AAD", "silver_dark": "#566175",
    "gold_hi": "#F3D584", "gold": "#D6A93F", "gold_dark": "#9A7422", "gold_ink": "#5E4510",
    "orange": "#E8792B",
    "parch_hi": "#FCF5E1", "parch": "#F2E3C0", "parch_edge": "#BFA572", "ink": "#1B2238",
}
SUITS = {  # main, dark (outline + index), light (highlight)
    "oros":    {"main": "#E2A626", "dark": "#7C5206", "light": "#F7D676", "deep": "#B07A12"},
    "copas":   {"main": "#BF3440", "dark": "#7E1822", "light": "#E8808A", "deep": "#8E1F2B"},
    "espadas": {"main": "#2B62A8", "dark": "#15345F", "light": "#8FB4E3", "deep": "#1E4A84"},
    "bastos":  {"main": "#2F8552", "dark": "#174A2C", "light": "#7CC492", "deep": "#1F6239"},
}
SUIT_ORDER = ["oros", "copas", "espadas", "bastos"]
RANKS = [1, 2, 3, 4, 5, 6, 7, 10, 11, 12]
PROTOTYPES = [("bastos", 1), ("copas", 5), ("espadas", 7), ("oros", 12)]

# Pip layouts copied from the original generator (UI-Design/Generated/tools/gen_cards.py) so the
# deck keeps its exact composition: rank -> (symbol size, centres) in 360x540 units.
LX, RX = 127, 233
LAYOUTS = {
    1: (228, [(180, 270)]),
    2: (132, [(180, 165), (180, 375)]),
    3: (118, [(180, 132), (180, 270), (180, 408)]),
    4: (122, [(LX, 172), (RX, 172), (LX, 368), (RX, 368)]),
    5: (110, [(LX, 160), (RX, 160), (180, 270), (LX, 380), (RX, 380)]),
    6: (104, [(LX, 136), (RX, 136), (LX, 270), (RX, 270), (LX, 404), (RX, 404)]),
    7: (96, [(LX, 134), (RX, 134), (96, 270), (180, 270), (264, 270), (LX, 406), (RX, 406)]),
}
PIP_SCALE = {"oros": 0.88}
# rev2: the large central Bastos illustration (ace and courts) is drawn 9% smaller; pips are unchanged
CENTRE_SCALE = {"bastos": 0.91}
INDEX_PIP = {"oros": 30, "copas": 34, "espadas": 42, "bastos": 40}   # slender suits need a taller box   # the coin fills its box; same correction as the original deck

INNER8 = math.cos(math.pi / 4) / math.cos(math.pi / 8)  # octagram made of two squares


# ------------------------------------------------------------------ small helpers
def hexc(h, a=1.0):
    h = h.lstrip("#")
    return (int(h[0:2], 16) / 255, int(h[2:4], 16) / 255, int(h[4:6], 16) / 255, a)


def src(ctx, h, a=1.0):
    ctx.set_source_rgba(*hexc(h, a))


def rrect(ctx, x, y, w, h, r):
    ctx.new_sub_path()
    ctx.arc(x + w - r, y + r, r, -math.pi / 2, 0)
    ctx.arc(x + w - r, y + h - r, r, 0, math.pi / 2)
    ctx.arc(x + r, y + h - r, r, math.pi / 2, math.pi)
    ctx.arc(x + r, y + r, r, math.pi, 3 * math.pi / 2)
    ctx.close_path()


def poly(ctx, pts):
    ctx.move_to(*pts[0])
    for p in pts[1:]:
        ctx.line_to(*p)
    ctx.close_path()


def star8_pts(cx, cy, R, rot=0.0, inner=INNER8):
    return [(cx + (R if i % 2 == 0 else R * inner) * math.cos(math.radians(rot) + i * math.pi / 8),
             cy + (R if i % 2 == 0 else R * inner) * math.sin(math.radians(rot) + i * math.pi / 8))
            for i in range(16)]


def ngon_pts(cx, cy, R, n, rot=0.0):
    return [(cx + R * math.cos(math.radians(rot) + 2 * math.pi * i / n),
             cy + R * math.sin(math.radians(rot) + 2 * math.pi * i / n)) for i in range(n)]


def lin(x0, y0, x1, y1, stops):
    g = cairo.LinearGradient(x0, y0, x1, y1)
    for off, col, *a in stops:
        g.add_color_stop_rgba(off, *hexc(col, a[0] if a else 1.0))
    return g


def rad(cx, cy, r0, r1, stops, fx=None, fy=None):
    g = cairo.RadialGradient(cx if fx is None else fx, cy if fy is None else fy, r0, cx, cy, r1)
    for off, col, *a in stops:
        g.add_color_stop_rgba(off, *hexc(col, a[0] if a else 1.0))
    return g


def gold_v(y0, y1):
    """Antique-gold vertical gradient (top light, darker lip)."""
    return lin(0, y0, 0, y1, [(0, PAL["gold_hi"]), (.45, PAL["gold"]), (1, PAL["gold_dark"])])


def fill_stroke(ctx, fill, stroke_col, lw):
    ctx.set_source(fill) if isinstance(fill, cairo.Pattern) else src(ctx, fill)
    ctx.fill_preserve()
    src(ctx, stroke_col)
    ctx.set_line_width(lw)
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.stroke()


def diamond(ctx, cx, cy, r, fill=PAL["gold"], edge=PAL["gold_ink"], lw=1.0):
    poly(ctx, ngon_pts(cx, cy, r, 4, 90))
    fill_stroke(ctx, fill, edge, lw)


# ------------------------------------------------------------------ textures (deterministic)
def _noise(shape, cell, rng):
    h, w = shape
    small = rng.random((max(2, h // cell + 2), max(2, w // cell + 2))).astype(np.float32)
    img = Image.fromarray((small * 255).astype(np.uint8), "L").resize((w + cell * 2, h + cell * 2), Image.BICUBIC)
    return np.asarray(img, np.float32)[cell:cell + h, cell:cell + w] / 255.0


_BUFS = []


def texture_surface(kind, seed=7):
    """RGBA grain at 2x card size as a cairo surface (premultiplied BGRA)."""
    rng = np.random.default_rng(seed)
    h, w = H * 2, W * 2
    mottle = 0.6 * _noise((h, w), 90, rng) + 0.4 * _noise((h, w), 26, rng)
    fine = _noise((h, w), 2, rng)
    fibres = _noise((h, w), 3, rng) * _noise((h, w), 40, rng)   # sparse lighter streaks
    if kind == "parchment":
        dark = np.clip((mottle - 0.5) * 0.12 + (fine - 0.5) * 0.05, 0, 1)
        col = np.array([0xA8, 0x7E, 0x3C], np.float32) / 255
        alpha = np.clip(dark, 0, 0.055)
        light = np.clip((fibres - 0.55) * 0.5, 0, 0.06)
        rgb = col * (alpha / np.maximum(alpha + light, 1e-6))[..., None] + (light / np.maximum(alpha + light, 1e-6))[..., None]
        a = alpha + light
    else:  # navy grain: faint light speckle and darker mottling
        a_light = np.clip((fine - 0.62) * 0.25, 0, 0.05)
        a_dark = np.clip((mottle - 0.5) * 0.30, 0, 0.10)
        a = a_light + a_dark
        rgb = (np.array([0.55, 0.65, 0.95], np.float32) * (a_light / np.maximum(a, 1e-6))[..., None]
               + np.array([0.0, 0.0, 0.02], np.float32) * (a_dark / np.maximum(a, 1e-6))[..., None])
    pre = np.clip(rgb * a[..., None], 0, 1)
    bgra = np.dstack([pre[..., 2], pre[..., 1], pre[..., 0], a]).clip(0, 1)
    data = (bgra * 255 + 0.5).astype(np.uint8)
    stride = cairo.ImageSurface.format_stride_for_width(cairo.FORMAT_ARGB32, w)
    buf = bytearray(stride * h)
    arr = np.frombuffer(buf, np.uint8).reshape(h, stride)
    arr[:, :w * 4] = data.reshape(h, w * 4)
    surf = cairo.ImageSurface.create_for_data(buf, cairo.FORMAT_ARGB32, w, h, stride)
    _BUFS.append(buf)   # cairo does not own the pixel buffer; keep it alive
    return surf


_TEX = {}


def paint_texture(ctx, kind):
    if kind not in _TEX:
        _TEX[kind] = texture_surface(kind, 7 if kind == "parchment" else 11)
    ctx.save()
    ctx.scale(0.5, 0.5)
    ctx.set_source_surface(_TEX[kind], 0, 0)
    ctx.get_source().set_filter(cairo.FILTER_GOOD)
    ctx.paint()
    ctx.restore()


# ------------------------------------------------------------------ suit symbols (unit box, centre 0,0)
def _sym_oros(ctx, c):
    lw = 0.028
    ctx.arc(0, 0, .46, 0, 2 * math.pi)
    fill_stroke(ctx, rad(0, 0, 0, .46, [(0, c["light"]), (.55, c["main"]), (1, c["deep"])], -.14, -.16), c["dark"], lw)
    # beaded rim
    for i in range(24):
        a = 2 * math.pi * i / 24
        ctx.arc(.405 * math.cos(a), .405 * math.sin(a), .026, 0, 2 * math.pi)
        fill_stroke(ctx, PAL["gold_hi"], c["dark"], .012)
    ctx.arc(0, 0, .345, 0, 2 * math.pi)
    fill_stroke(ctx, rad(0, 0, 0, .35, [(0, c["main"]), (1, c["deep"])], -.08, -.1), c["dark"], .022)
    # zellige khatam (8-point star) at the heart of the coin
    poly(ctx, star8_pts(0, 0, .27, 22.5))
    fill_stroke(ctx, rad(0, 0, 0, .27, [(0, "#FFF6D6"), (1, c["light"])], -.06, -.08), c["dark"], .022)
    poly(ctx, star8_pts(0, 0, .15, 0))
    fill_stroke(ctx, c["main"], c["dark"], .016)
    ctx.arc(0, 0, .055, 0, 2 * math.pi)
    fill_stroke(ctx, c["dark"], c["dark"], .01)


def _bowl_path(ctx):
    ctx.move_to(-.33, -.31)
    ctx.curve_to(-.33, -.02, -.17, .10, 0, .10)
    ctx.curve_to(.17, .10, .33, -.02, .33, -.31)
    ctx.close_path()


def _sym_copas(ctx, c):
    lw = .026
    red = lin(-.33, 0, .33, 0, [(0, c["deep"]), (.22, c["light"]), (.5, c["main"]), (1, c["deep"])])
    # foot
    ctx.move_to(-.06, .26)
    ctx.curve_to(-.08, .34, -.22, .37, -.27, .41)
    ctx.line_to(.27, .41)
    ctx.curve_to(.22, .37, .08, .34, .06, .26)
    ctx.close_path()
    fill_stroke(ctx, red, c["dark"], lw)
    rrect(ctx, -.30, .395, .60, .075, .03)
    fill_stroke(ctx, gold_v(.395, .47), PAL["gold_ink"], .018)
    # stem
    rrect(ctx, -.05, .07, .10, .22, .02)
    fill_stroke(ctx, red, c["dark"], lw)
    ctx.save()
    ctx.translate(0, .175)
    ctx.scale(1, .55)
    ctx.arc(0, 0, .095, 0, 2 * math.pi)
    ctx.restore()
    fill_stroke(ctx, gold_v(.12, .23), PAL["gold_ink"], .018)
    # bowl
    _bowl_path(ctx)
    fill_stroke(ctx, red, c["dark"], lw)
    # engraved gold band with lozenges, clipped to the bowl
    ctx.save()
    _bowl_path(ctx)
    ctx.clip()
    ctx.rectangle(-.4, -.25, .8, .075)
    fill_stroke(ctx, gold_v(-.25, -.175), PAL["gold_ink"], .014)
    for i in range(-3, 4):
        diamond(ctx, i * .09, -.2125, .028, c["main"], c["dark"], .01)
    ctx.restore()
    # highlight
    ctx.move_to(-.23, -.14)
    ctx.curve_to(-.22, -.04, -.16, .03, -.09, .06)
    src(ctx, "#FFFFFF", .45)
    ctx.set_line_width(.028)
    ctx.set_line_cap(cairo.LINE_CAP_ROUND)
    ctx.stroke()
    # rim
    rrect(ctx, -.37, -.40, .74, .10, .045)
    fill_stroke(ctx, gold_v(-.40, -.30), PAL["gold_ink"], .02)
    rrect(ctx, -.31, -.372, .62, .022, .011)
    src(ctx, "#FFF2C4", .8)
    ctx.fill()


def _sym_espadas(ctx, c):
    lw = .024
    blade = [(0, -.49), (.07, -.38), (.058, .16), (-.058, .16), (-.07, -.38)]
    poly(ctx, blade)
    fill_stroke(ctx, lin(-.07, 0, .07, 0, [(0, c["light"]), (.48, c["light"]), (.52, c["main"]), (1, c["deep"])]),
                c["dark"], lw)
    ctx.move_to(0, -.40)
    ctx.line_to(0, .12)
    src(ctx, "#FFFFFF", .55)
    ctx.set_line_width(.014)
    ctx.stroke()
    # grip with gold wrap
    rrect(ctx, -.042, .20, .084, .21, .02)
    fill_stroke(ctx, c["dark"], c["dark"], .01)
    ctx.save()
    rrect(ctx, -.042, .20, .084, .21, .02)
    ctx.clip()
    src(ctx, PAL["gold"], .9)
    ctx.set_line_width(.016)
    for k in range(6):
        y = .21 + k * .038
        ctx.move_to(-.05, y + .02)
        ctx.line_to(.05, y - .02)
        ctx.stroke()
    ctx.restore()
    # cross-guard with curled quillons
    rrect(ctx, -.22, .145, .44, .07, .035)
    fill_stroke(ctx, gold_v(.145, .215), PAL["gold_ink"], .018)
    for s in (-1, 1):
        ctx.arc(s * .245, .18, .052, 0, 2 * math.pi)
        fill_stroke(ctx, gold_v(.13, .23), PAL["gold_ink"], .018)
        ctx.arc(s * .245, .18, .018, 0, 2 * math.pi)
        src(ctx, c["main"])
        ctx.fill()
    diamond(ctx, 0, .18, .04, c["main"], PAL["gold_ink"], .012)
    # pommel
    ctx.arc(0, .445, .055, 0, 2 * math.pi)
    fill_stroke(ctx, gold_v(.39, .5), PAL["gold_ink"], .018)
    poly(ctx, star8_pts(0, .445, .03))
    src(ctx, "#FFF2C4")
    ctx.fill()


def _club_path(ctx):
    ctx.move_to(-.175, -.30)
    ctx.curve_to(-.20, -.52, .20, -.52, .175, -.30)       # domed, heavy head
    ctx.curve_to(.16, -.10, .07, .12, .058, .37)           # right flank tapering to the grip
    ctx.line_to(-.058, .37)
    ctx.curve_to(-.07, .12, -.16, -.10, -.175, -.30)
    ctx.close_path()


def _sym_bastos(ctx, c):
    ctx.save()
    ctx.rotate(math.radians(32))   # head leans right, as in the original deck
    ctx.scale(1.05, 1.05)
    _club_path(ctx)
    fill_stroke(ctx, lin(-.16, 0, .16, 0, [(0, c["deep"]), (.25, c["light"]), (.55, c["main"]), (1, c["deep"])]),
                c["dark"], .026)
    ctx.save()
    _club_path(ctx)
    ctx.clip()
    # quiet wood grain along the shaft
    src(ctx, c["dark"], .35)
    ctx.set_line_width(.010)
    for x0 in (-.075, .085):
        ctx.move_to(x0, -.36)
        ctx.curve_to(x0 * 1.05, -.20, x0 * .7, -.04, x0 * .45, .12)
        ctx.stroke()
    # gold zellige inlay on the head
    poly(ctx, star8_pts(0, -.31, .075, 22.5))
    fill_stroke(ctx, gold_v(-.385, -.235), PAL["gold_ink"], .012)
    ctx.arc(0, -.31, .022, 0, 2 * math.pi)
    src(ctx, c["main"])
    ctx.fill()
    # engraved gold collar with lozenges
    ctx.rectangle(-.3, .02, .6, .085)
    fill_stroke(ctx, gold_v(.02, .105), PAL["gold_ink"], .014)
    for i in (-1, 0, 1):
        diamond(ctx, i * .05, .0625, .022, c["main"], c["dark"], .008)
    ctx.restore()
    # gold butt cap
    rrect(ctx, -.075, .35, .15, .10, .04)
    fill_stroke(ctx, gold_v(.35, .45), PAL["gold_ink"], .016)
    # highlight streak on the head
    ctx.move_to(-.09, -.36)
    ctx.curve_to(-.1, -.25, -.08, -.12, -.06, -.02)
    src(ctx, "#FFFFFF", .4)
    ctx.set_line_width(.026)
    ctx.set_line_cap(cairo.LINE_CAP_ROUND)
    ctx.stroke()
    ctx.restore()


SYMBOLS = {"oros": _sym_oros, "copas": _sym_copas, "espadas": _sym_espadas, "bastos": _sym_bastos}


def draw_symbol(ctx, suit, cx, cy, size, rotate=0.0):
    ctx.save()
    ctx.translate(cx, cy)
    if rotate:
        ctx.rotate(rotate)
    ctx.scale(size, size)
    SYMBOLS[suit](ctx, SUITS[suit])
    ctx.restore()


# ------------------------------------------------------------------ court emblems (unit box)
def _emblem(ctx, rank, suit, cx, cy, size):
    c = SUITS[suit]
    ctx.save()
    ctx.translate(cx, cy)
    ctx.scale(size, size)
    if rank == 10:      # Sota: gold sun-rosette (16 points) with a suit-coloured jewel
        poly(ctx, star8_pts(0, 0, .44, 22.5))
        fill_stroke(ctx, gold_v(-.44, .44), PAL["gold_ink"], .03)
        poly(ctx, star8_pts(0, 0, .44, 0))
        fill_stroke(ctx, gold_v(-.44, .44), PAL["gold_ink"], .03)
        ctx.arc(0, 0, .2, 0, 2 * math.pi)
        fill_stroke(ctx, PAL["parch_hi"], PAL["gold_ink"], .025)
        ctx.arc(0, 0, .11, 0, 2 * math.pi)
        fill_stroke(ctx, rad(0, 0, 0, .11, [(0, c["light"]), (1, c["main"])], -.03, -.04), c["dark"], .02)
    elif rank == 11:    # Caballo: horseshoe, silver with gold nails
        ctx.new_path()
        ctx.arc(0, .02, .40, math.radians(125), math.radians(415))
        ctx.arc_negative(0, .02, .22, math.radians(415), math.radians(125))
        ctx.close_path()
        fill_stroke(ctx, lin(0, -.4, 0, .4, [(0, PAL["silver_hi"]), (.5, PAL["silver"]), (1, PAL["silver_mid"])]),
                    PAL["silver_dark"], .035)
        for a in (160, 205, 250, 290, 335, 380):
            x, y = .31 * math.cos(math.radians(a)), .02 + .31 * math.sin(math.radians(a))
            ctx.arc(x, y, .035, 0, 2 * math.pi)
            fill_stroke(ctx, PAL["gold"], PAL["gold_ink"], .012)
    else:               # Rey: crown with arched points, star finials and suit jewels
        crown = [(-.40, .26), (-.44, -.16), (-.22, .04), (0, -.30), (.22, .04), (.44, -.16), (.40, .26)]
        poly(ctx, crown)
        fill_stroke(ctx, gold_v(-.3, .3), PAL["gold_ink"], .032)
        rrect(ctx, -.42, .20, .84, .14, .04)
        fill_stroke(ctx, gold_v(.2, .34), PAL["gold_ink"], .028)
        for x, y in [(-.44, -.21), (0, -.36), (.44, -.21)]:
            poly(ctx, star8_pts(x, y, .085))
            fill_stroke(ctx, PAL["gold_hi"], PAL["gold_ink"], .02)
        for x in (-.24, 0, .24):
            diamond(ctx, x, .27, .05, c["main"], c["dark"], .014)
    ctx.restore()


# ------------------------------------------------------------------ card template
def _card_clip(ctx):
    rrect(ctx, 0, 0, W, H, CORNER)


def _face_base(ctx, court, suit):
    _card_clip(ctx)
    ctx.clip()
    ctx.set_source(lin(0, 0, 0, H, [(0, PAL["parch_hi"]), (1, PAL["parch"])]))
    ctx.paint()
    paint_texture(ctx, "parchment")
    # soft warm vignette towards the edges
    ctx.set_source(rad(W / 2, H / 2, 120, 360, [(0, "#000000", 0), (1, "#6B4E20", .10)]))
    ctx.paint()
    # card stock edge
    rrect(ctx, .9, .9, W - 1.8, H - 1.8, CORNER - .9)
    src(ctx, PAL["parch_edge"])
    ctx.set_line_width(1.8)
    ctx.stroke()
    # double gold frame
    rrect(ctx, 11, 11, W - 22, H - 22, 17)
    ctx.set_source(gold_v(0, H))
    ctx.set_line_width(2.6)
    ctx.stroke()
    rrect(ctx, 16.5, 16.5, W - 33, H - 33, 12)
    src(ctx, PAL["gold"], .85)
    ctx.set_line_width(1.0)
    ctx.stroke()
    if court:   # courts get a third, suit-coloured rule (quick read of a court card)
        rrect(ctx, 20.5, 20.5, W - 41, H - 41, 9)
        src(ctx, SUITS[suit]["main"], .55)
        ctx.set_line_width(1.0)
        ctx.stroke()
    # zellige corner stars on the free corners (180-degree symmetric with the indices)
    for (x, y) in [(W - 30, 30), (30, H - 30)]:
        poly(ctx, star8_pts(x, y, 9))
        fill_stroke(ctx, gold_v(y - 9, y + 9), PAL["gold_ink"], .8)
        poly(ctx, star8_pts(x, y, 4.2, 22.5))
        src(ctx, PAL["parch_hi"])
        ctx.fill()
    # gold lozenges at the middle of the top and bottom frame rules
    for y in (11, H - 11):
        diamond(ctx, W / 2, y, 4.6, PAL["gold"], PAL["gold_ink"], .7)


def _index(ctx, suit, rank):
    """Rank numeral + small suit pip, top-left. Called twice (second time rotated 180)."""
    c = SUITS[suit]
    txt = str(rank)
    ctx.save()
    ctx.select_font_face(NUMERAL_FONT, cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_BOLD)
    ctx.set_font_size(58)
    xb, yb, tw, th, _, _ = ctx.text_extents(txt)
    cap = 40.0                       # visual numeral height (same for every rank)
    sy = cap / th
    sx = min(sy, 54.0 / tw)          # two-digit ranks are narrowed slightly instead of shrunk
    cx = 49 if len(txt) > 1 else 45
    top = 26.0
    ctx.translate(cx - (xb + tw / 2) * sx, top - yb * sy)
    ctx.scale(sx, sy)
    ctx.move_to(0, 0)
    ctx.text_path(txt)
    ctx.restore()
    ctx.set_source(lin(0, top, 0, top + cap, [(0, c["main"]), (.35, c["dark"]), (1, c["dark"])]))
    ctx.fill()
    pip = INDEX_PIP[suit]
    draw_symbol(ctx, suit, cx, top + cap + 6 + pip / 2, pip)


def _medallion(ctx, suit, cy, R, court):
    """Interlaced octagram (two squares) behind the ace / court symbol. rev2: quieter, so the symbol leads."""
    c = SUITS[suit]
    cx = W / 2
    poly(ctx, star8_pts(cx, cy, R))
    ctx.set_source(rad(cx, cy, 0, R, [(0, c["light"], .20), (1, c["light"], .07)]))
    ctx.fill()
    # the two squares as fine gold strapwork bands
    for rot in (0, 45):
        poly(ctx, ngon_pts(cx, cy, R, 4, rot))
        src(ctx, PAL["gold_ink"], .45 if court else .28)
        ctx.set_line_width(3.6 if court else 3.0)
        ctx.set_line_join(cairo.LINE_JOIN_MITER)
        ctx.stroke_preserve()
        src(ctx, PAL["gold"], .85 if court else .7)
        ctx.set_line_width(2.0 if court else 1.6)
        ctx.stroke()
    poly(ctx, star8_pts(cx, cy, R * .86))
    src(ctx, c["dark"] if court else PAL["gold"], .45 if court else .35)
    ctx.set_line_width(1.0)
    ctx.stroke()
    for i in range(8):   # small gold studs on the outer star points
        a = math.radians(i * 45)
        x, y = cx + (R + 8) * math.cos(a), cy + (R + 8) * math.sin(a)
        diamond(ctx, x, y, 2.8, PAL["gold"], PAL["gold_ink"], .5)


def draw_face(ctx, suit, rank):
    court = rank >= 10
    ctx.save()
    _face_base(ctx, court, suit)
    if not court:
        size, pos = LAYOUTS[rank]
        if rank == 1:
            _medallion(ctx, suit, 270, 130, False)
        s = size * PIP_SCALE.get(suit, 1.0)
        if rank == 1:
            s *= CENTRE_SCALE.get(suit, 1.0)
        for (x, y) in pos:
            draw_symbol(ctx, suit, x, y, s)
    else:
        _medallion(ctx, suit, 282, 116, True)
        draw_symbol(ctx, suit, W / 2, 282, 168 * PIP_SCALE.get(suit, 1.0) * CENTRE_SCALE.get(suit, 1.0))
        _emblem(ctx, rank, suit, W / 2, 110, 72)
        n = rank - 9     # 1, 2 or 3 gold lozenges: quick rank read, as in the original deck
        for i in range(n):
            diamond(ctx, W / 2 + (i - (n - 1) / 2) * 26, 448, 8.5, PAL["gold"], PAL["gold_ink"], 1.2)
    _index(ctx, suit, rank)
    ctx.save()
    ctx.translate(W, H)
    ctx.rotate(math.pi)
    _index(ctx, suit, rank)
    ctx.restore()
    ctx.restore()


# ------------------------------------------------------------------ card back
def draw_back(ctx):
    ctx.save()
    _card_clip(ctx)
    ctx.clip()
    src(ctx, PAL["navy_deep"])
    ctx.paint()
    # field with a soft central light
    fx, fy, fw, fh = 18, 18, W - 36, H - 36
    rrect(ctx, fx, fy, fw, fh, 11)
    ctx.set_source(rad(W / 2, H / 2, 0, 330, [(0, "#1B438A"), (.55, PAL["navy_mid"]), (1, PAL["navy"])]))
    ctx.fill()
    ctx.save()
    rrect(ctx, fx, fy, fw, fh, 11)
    ctx.clip()
    # star-and-cross zellige: 8-point stars on a square grid, drawn as interlaced strapwork
    P = 60.0
    nodes = [(W / 2 + i * P, H / 2 + j * P) for j in range(-5, 6) for i in range(-3, 4)]
    for (x, y) in nodes:
        poly(ctx, star8_pts(x, y, P / 2 - .8))
        ctx.set_source(rad(x, y, 0, P / 2, [(0, "#2456A8"), (1, PAL["royal"])]))
        ctx.fill()
    for width, col, a in [(4.6, PAL["navy_deep"], .95), (2.2, "#4677CC", .8)]:
        for (x, y) in nodes:
            poly(ctx, star8_pts(x, y, P / 2 - .8))
            src(ctx, col, a)
            ctx.set_line_width(width)
            ctx.set_line_join(cairo.LINE_JOIN_MITER)
            ctx.stroke()
    for (x, y) in nodes:   # rev2: one quiet inner star per tile; no outlines, studs or sparkles
        poly(ctx, star8_pts(x, y, 9, 22.5))
        src(ctx, PAL["navy"], .85)
        ctx.fill()
    paint_texture(ctx, "navy")
    # quiet the lattice under the medallion so the emblem reads at small size
    ctx.set_source(rad(W / 2, H / 2, 90, 150, [(0, PAL["navy_deep"], .9), (1, PAL["navy_deep"], 0)]))
    ctx.paint()
    ctx.restore()
    # gold frame: outer rule, inner rule, mid-edge lozenges
    rrect(ctx, 9, 9, W - 18, H - 18, 18)
    ctx.set_source(gold_v(0, H))
    ctx.set_line_width(2.6)
    ctx.stroke()
    rrect(ctx, fx, fy, fw, fh, 11)
    src(ctx, PAL["gold"], .9)
    ctx.set_line_width(1.4)
    ctx.stroke()
    for (x, y) in [(W / 2, 13.5), (W / 2, H - 13.5), (13.5, H / 2), (W - 13.5, H / 2)]:
        diamond(ctx, x, y, 5, PAL["gold"], PAL["gold_ink"], .7)
    # corner medallions
    for (x, y) in [(36, 36), (W - 36, 36), (36, H - 36), (W - 36, H - 36)]:
        ctx.arc(x, y, 24, 0, 2 * math.pi)
        fill_stroke(ctx, PAL["navy_deep"], PAL["gold"], 2.2)
        for rot in (22.5, 0):
            poly(ctx, star8_pts(x, y, 18, rot))
            fill_stroke(ctx, gold_v(y - 18, y + 18), PAL["gold_ink"], .7)
        poly(ctx, star8_pts(x, y, 8, 22.5))
        fill_stroke(ctx, PAL["royal"], PAL["gold_ink"], .6)
    # central medallion
    cx, cy = W / 2, H / 2
    for i in range(8):   # rays of outward-pointing lozenges around the medallion
        a = math.radians(i * 45)
        rr, ln, wd = 108, 9.5, 4.0
        ux, uy = math.cos(a), math.sin(a)
        px, py = cx + rr * ux, cy + rr * uy
        poly(ctx, [(px - ln * ux, py - ln * uy), (px - wd * uy, py + wd * ux),
                   (px + ln * ux, py + ln * uy), (px + wd * uy, py - wd * ux)])
        fill_stroke(ctx, PAL["gold"], PAL["gold_ink"], .6)
    ctx.arc(cx, cy, 92, 0, 2 * math.pi)
    fill_stroke(ctx, rad(cx, cy, 0, 92, [(0, PAL["navy_mid"]), (1, PAL["navy_deep"])]), PAL["gold_ink"], 4.5)
    ctx.arc(cx, cy, 92, 0, 2 * math.pi)
    ctx.set_source(gold_v(cy - 92, cy + 92))
    ctx.set_line_width(2.8)
    ctx.stroke()
    ctx.arc(cx, cy, 82, 0, 2 * math.pi)
    src(ctx, PAL["gold"], .9)
    ctx.set_line_width(1.1)
    ctx.stroke()
    # 16-point gold rosette (two octagrams), navy heart, gold khatam
    poly(ctx, star8_pts(cx, cy, 64, 22.5))
    fill_stroke(ctx, gold_v(cy - 64, cy + 64), PAL["gold_ink"], 1.4)
    poly(ctx, star8_pts(cx, cy, 64, 0))
    fill_stroke(ctx, lin(0, cy - 64, 0, cy + 64, [(0, "#FBE7A8"), (.5, PAL["gold"]), (1, "#B8892C")]),
                PAL["gold_ink"], 1.4)
    poly(ctx, star8_pts(cx, cy, 40, 22.5))
    fill_stroke(ctx, rad(cx, cy, 0, 40, [(0, PAL["royal"]), (1, PAL["navy"])]), PAL["gold_ink"], 1.2)
    poly(ctx, star8_pts(cx, cy, 26, 0))
    fill_stroke(ctx, gold_v(cy - 26, cy + 26), PAL["gold_ink"], 1.0)
    ctx.arc(cx, cy, 7, 0, 2 * math.pi)
    fill_stroke(ctx, PAL["royal"], PAL["gold_ink"], 1.0)
    # thin gold edge so the back keeps its silhouette on the navy table
    rrect(ctx, .9, .9, W - 1.8, H - 1.8, CORNER - .9)
    src(ctx, PAL["gold_dark"])
    ctx.set_line_width(1.8)
    ctx.stroke()
    ctx.restore()


# ------------------------------------------------------------------ output
def render_png(draw, path, ss=4):
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, W * ss, H * ss)
    ctx = cairo.Context(surf)
    ctx.set_antialias(cairo.ANTIALIAS_BEST)
    ctx.scale(ss, ss)
    draw(ctx)
    surf.flush()
    big = Image.frombuffer("RGBA", (W * ss, H * ss), bytes(surf.get_data()), "raw", "BGRa", surf.get_stride(), 1)
    img = big.resize((W, H), Image.LANCZOS)   # Pillow resizes RGBA premultiplied: no dark fringes
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.save(path, optimize=True)
    return img


def render_svg(draw, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    surf = cairo.SVGSurface(path, W, H)
    surf.set_document_unit(cairo.SVGUnit.PX)
    ctx = cairo.Context(surf)
    draw(ctx)
    surf.finish()


def face_name(suit, rank):
    return f"card_{suit}_{rank:02d}"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--prototypes", action="store_true")
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--card", nargs=2, metavar=("SUIT", "RANK"))
    ap.add_argument("--svg", action="store_true", help="also write SVG sources to source/svg")
    ap.add_argument("--ss", type=int, default=4)
    a = ap.parse_args()

    if a.prototypes:
        out_back = out_faces = os.path.join(ROOT, "previews", "prototypes")
        todo = PROTOTYPES
    else:
        out_back, out_faces = os.path.join(ROOT, "back"), os.path.join(ROOT, "faces")
        todo = [(s, r) for s in SUIT_ORDER for r in RANKS] if a.all or not a.card else [(a.card[0], int(a.card[1]))]

    render_png(draw_back, os.path.join(out_back, "card_back.png"), a.ss)
    if a.svg:
        render_svg(draw_back, os.path.join(HERE, "svg", "card_back.svg"))
    for suit, rank in todo:
        if suit not in SUITS or rank not in RANKS:
            raise SystemExit(f"invalid card: {suit} {rank}")
        draw = lambda ctx, s=suit, r=rank: draw_face(ctx, s, r)
        render_png(draw, os.path.join(out_faces, face_name(suit, rank) + ".png"), a.ss)
        if a.svg:
            render_svg(draw, os.path.join(HERE, "svg", face_name(suit, rank) + ".svg"))
    print(f"wrote back + {len(todo)} faces")


if __name__ == "__main__":
    main()
