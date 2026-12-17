"""Phase D validation of Cards V2. Reads the PNGs only (never the generator's data), so it checks
what was actually rendered.

  python3 qa_validate.py --orig <extracted original Cards folder> --unity <Assets/Zellige/Resources/Zellige/Cards>

Writes documentation/validation_results.csv and prints a summary. Exit code 1 if any check fails.
"""
import argparse
import csv
import hashlib
import math
import os
import sys
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
SUITS = ["oros", "copas", "espadas", "bastos"]
RANKS = [1, 2, 3, 4, 5, 6, 7, 10, 11, 12]
SUIT_DARK = {"oros": (124, 82, 6), "copas": (126, 24, 34), "espadas": (21, 52, 95), "bastos": (23, 74, 44)}


def md5(path):
    return hashlib.md5(open(path, "rb").read()).hexdigest()


def rgb(img):
    return np.asarray(img.convert("RGB")).astype(int)


def suit_mask(a, suit):
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    if suit == "copas":
        return (r > g + 60) & (r > b + 40)
    if suit == "espadas":
        return (b > r + 50) & (b > g + 15)
    if suit == "bastos":
        return (g > r + 25) & (g > b + 5) & (g < 230)
    # oros: saturated gold / brown body of the coin (excludes pale parchment and the faint medallion)
    return (r > b + 90) & (g > b + 40) & (r < 245)


def blobs(mask, min_px):
    """Connected components (4-neighbour) larger than min_px: list of (count, cx, cy, w, h)."""
    h, w = mask.shape
    lab = np.zeros((h, w), np.int32)
    out, n = [], 0
    for y, x in zip(*np.nonzero(mask)):
        if lab[y, x]:
            continue
        n += 1
        stack, pts = [(y, x)], []
        lab[y, x] = n
        while stack:
            cy, cx = stack.pop()
            pts.append((cy, cx))
            for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                ny, nx = cy + dy, cx + dx
                if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not lab[ny, nx]:
                    lab[ny, nx] = n
                    stack.append((ny, nx))
        if len(pts) >= min_px:
            p = np.array(pts)
            out.append((len(pts), p[:, 1].mean(), p[:, 0].mean(), np.ptp(p[:, 1]) + 1, np.ptp(p[:, 0]) + 1))
    return out


def morph(mask, open_px, close_px):
    m = Image.fromarray((mask * 255).astype(np.uint8))
    if open_px:
        m = m.filter(ImageFilter.MinFilter(open_px)).filter(ImageFilter.MaxFilter(open_px))
    if close_px:
        m = m.filter(ImageFilter.MaxFilter(close_px)).filter(ImageFilter.MinFilter(close_px))
    return np.asarray(m) > 127


def fill_holes(mask):
    """Fill enclosed holes: everything not reachable from the border through background."""
    from collections import deque
    h, w = mask.shape
    outside = np.zeros_like(mask)
    q = deque()
    for y in range(h):
        for x in (0, w - 1):
            if not mask[y, x] and not outside[y, x]:
                outside[y, x] = True; q.append((y, x))
    for x in range(w):
        for y in (0, h - 1):
            if not mask[y, x] and not outside[y, x]:
                outside[y, x] = True; q.append((y, x))
    while q:
        y, x = q.popleft()
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            ny, nx = y + dy, x + dx
            if 0 <= ny < h and 0 <= nx < w and not mask[ny, nx] and not outside[ny, nx]:
                outside[ny, nx] = True; q.append((ny, nx))
    return ~outside


def gold_mask(a):
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    return (r > b + 70) & (g > b + 30)


def blank_furniture(m):
    """Remove index boxes, corner stars, frame and its mid-edge lozenges."""
    m = m.copy()
    m[:130, :95] = False       # top-left index
    m[410:, 265:] = False      # bottom-right index (rotated)
    m[:52, 300:] = False       # top-right corner star
    m[488:, :60] = False       # bottom-left corner star
    m[:28, :] = m[-28:, :] = False
    m[:, :28] = m[:, -28:] = False
    return m


def central_symbol_count(a, suit, rank):
    """Pips 2-7: whole symbol silhouettes (suit colour + gold parts, holes filled).
    Ace / courts: the suit-colour mass inside the medallion zone (emblem and lozenges excluded)."""
    if rank in (2, 3, 4, 5, 6, 7):
        m = blank_furniture(suit_mask(a, suit) | gold_mask(a))   # no opening: it cuts swords at the guard
        if suit == "espadas":   # blade and guard meet through blended outline pixels; swords are far apart
            m = morph(m, 0, 5)
        return blobs(fill_holes(m), 400)
    m = suit_mask(a, suit)
    m[:160, :] = False
    m[425:, :] = False
    m = blank_furniture(m)
    m = morph(m, 3, 25)
    return blobs(fill_holes(m), 400)


def index_suit(a):
    """Suit whose dark ink colour is closest to the dark pixels of the top-left index."""
    box = a[24:70, 15:90].reshape(-1, 3)
    dark = box[box.sum(1) < 330]
    if len(dark) < 30:
        return None, 0
    mean = dark.mean(0)
    best = min(SUIT_DARK, key=lambda k: np.linalg.norm(mean - np.array(SUIT_DARK[k])))
    return best, len(dark)


def ink(a):
    """Pixels clearly darker or more saturated than parchment."""
    mx, mn = a.max(-1), a.min(-1)
    return (mx - mn > 95) | (a.mean(-1) < 150)


def index_symmetry(img):
    """IoU between the ink of the top-left index and the 180-rotated bottom-right index."""
    a = rgb(img)
    tl = ink(a[20:128, 18:82])     # tight to the index so neighbouring pips do not enter the box
    br = np.rot90(ink(a[540 - 128:540 - 20, 360 - 82:360 - 18]), 2)
    union = (tl | br).sum()
    return float((tl & br).sum() / union) if union else 0.0


def court_marks(a):
    """Gold lozenges in the strip under the medallion, and the emblem type above it."""
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    gold = (r > b + 70) & (g > b + 30)
    strip = gold.copy()
    strip[:432, :] = False
    strip[466:, :] = False
    strip[:, :100] = strip[:, 260:] = False
    lozenges = len(blobs(strip, 40))
    reg = a[70:152, 130:230]
    rr, gg, bb = reg[..., 0], reg[..., 1], reg[..., 2]
    silver = ((abs(rr - gg) < 25) & (bb >= rr) & (rr > 120) & (rr < 245)).sum()
    goldpx = ((rr > bb + 70) & (gg > bb + 30))
    if silver > goldpx.sum():
        emblem = "horseshoe"
    else:
        ys, xs = np.nonzero(goldpx)
        aspect = (np.ptp(xs) + 1) / (np.ptp(ys) + 1)
        emblem = "crown" if aspect > 1.12 else "rosette"
    return lozenges, emblem


def club_angles(a):
    m = suit_mask(a, "bastos")
    m[:130, :95] = False
    m[410:, 265:] = False
    m = morph(m, 0, 9)   # bridge the gold collar so each club is measured whole
    out = []
    # PCA per blob
    h_, w_ = m.shape
    lab = np.zeros((h_, w_), np.int32)
    k = 0
    for y, x in zip(*np.nonzero(m)):
        if lab[y, x]:
            continue
        k += 1
        stack, pts = [(y, x)], []
        lab[y, x] = k
        while stack:
            cy, cx = stack.pop()
            pts.append((cy, cx))
            for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                ny, nx = cy + dy, cx + dx
                if 0 <= ny < h_ and 0 <= nx < w_ and m[ny, nx] and not lab[ny, nx]:
                    lab[ny, nx] = k
                    stack.append((ny, nx))
        if len(pts) < 1500:
            continue
        p = np.array(pts, float)
        ev, evec = np.linalg.eigh(np.cov(np.vstack([p[:, 1] - p[:, 1].mean(), p[:, 0] - p[:, 0].mean()])))
        vx, vy = evec[:, 1]
        ang = math.degrees(math.atan2(vx, -vy))
        ang = ang - 180 if ang > 90 else ang + 180 if ang < -90 else ang
        out.append(round(ang, 1))
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--orig", required=True)
    ap.add_argument("--unity", required=True)
    a = ap.parse_args()

    failures = []
    rows = []
    expected = {"card_back.png": os.path.join(ROOT, "back", "card_back.png")}
    for s in SUITS:
        for r in RANKS:
            expected[f"card_{s}_{r:02d}.png"] = os.path.join(ROOT, "faces", f"card_{s}_{r:02d}.png")

    # 1. file set
    orig_names = sorted(f for f in os.listdir(a.orig) if f.endswith(".png"))
    got = sorted(os.listdir(os.path.join(ROOT, "faces"))) + sorted(os.listdir(os.path.join(ROOT, "back")))
    if sorted(orig_names) != sorted(expected):
        failures.append("original file names differ from the expected 41")
    if sorted(got) != sorted(expected):
        failures.append(f"output folders do not hold exactly the 41 expected files: {sorted(set(got) ^ set(expected))}")
    svgs = sorted(f for f in os.listdir(os.path.join(HERE, "svg")) if f.endswith(".svg"))
    if sorted(s[:-4] for s in svgs) != sorted(n[:-4] for n in expected):
        failures.append("SVG sources do not match the 41 cards")

    omask = np.asarray(Image.open(os.path.join(a.orig, "card_back.png")))[..., 3]
    hashes = {}
    for name, path in sorted(expected.items()):
        img = Image.open(path)
        res = {"file": name, "size": f"{img.width}x{img.height}", "mode": img.mode}
        ok = img.size == (360, 540) and img.mode == "RGBA"
        al = np.asarray(img)[..., 3]
        res["corner_px_diff_vs_original"] = int(((al == 255) != (omask == 255)).sum())
        res["body_opaque"] = bool((al[30:-30, 30:-30] == 255).all() and (al[26:-26, :] == 255).all() and (al[:, 26:-26] == 255).all())
        res["corner_transparent"] = bool(al[0, 0] == 0 and al[0, -1] == 0 and al[-1, 0] == 0 and al[-1, -1] == 0)
        ok &= res["body_opaque"] and res["corner_transparent"] and res["corner_px_diff_vs_original"] < 150
        h = md5(path)
        res["md5"] = h
        if h in hashes:
            failures.append(f"{name} duplicates {hashes[h]}")
        hashes[h] = name
        # svg header
        root = ET.parse(os.path.join(HERE, "svg", name[:-4] + ".svg")).getroot()
        res["svg_size"] = f"{root.get('width')}x{root.get('height')}"
        ok &= res["svg_size"] in ("360x540", "360pxx540px", "360px x540px") or res["svg_size"].replace("px", "") == "360x540"

        arr = rgb(img)
        if name == "card_back.png":
            res.update(suit="-", rank="-", detected="back")
        else:
            _, suit, rk = name[:-4].split("_")
            rank = int(rk)
            res.update(suit=suit, rank=rank)
            isuit, _ = index_suit(arr)
            res["index_suit_detected"] = isuit
            ok &= isuit == suit
            res["index_symmetry_iou"] = round(index_symmetry(img), 3)
            ok &= res["index_symmetry_iou"] > 0.85
            if rank <= 7:
                found = central_symbol_count(arr, suit, rank)
                n = len(found)
                res["detected"] = f"{n} symbols"
                ok &= n == rank
                # same detector on the original card: count must agree and every pip must sit where the original's does
                ref = central_symbol_count(rgb(Image.open(os.path.join(a.orig, name))), suit, rank)
                if rank > 1 and len(ref) == n and n:
                    off = max(min(math.hypot(x - rx, y - ry) for (_, rx, ry, _, _) in ref) for (_, x, y, _, _) in found)
                    res["max_pip_offset_vs_original_px"] = round(off, 1)
                    ok &= off <= 6.0
                elif rank > 1:
                    ok = False
            else:
                n = len(central_symbol_count(arr, suit, rank))
                loz, emb = court_marks(arr)
                want = {10: "rosette", 11: "horseshoe", 12: "crown"}[rank]
                res["detected"] = f"{n} central symbol, {loz} lozenges, {emb}"
                ok &= n == 1 and loz == rank - 9 and emb == want
            if suit == "bastos":
                angs = club_angles(arr)
                res["club_angles"] = " ".join(map(str, angs))
                ok &= all(abs(x - 32) <= 1.0 for x in angs) and len(angs) >= 1
        res["result"] = "PASS" if ok else "FAIL"
        if not ok:
            failures.append(f"{name}: {res}")
        rows.append(res)

    # 3. originals untouched
    inv = {r["file"]: r["md5"] for r in csv.DictReader(open(os.path.join(ROOT, "documentation", "original_inventory.csv")))}
    changed = [n for n in inv if md5(os.path.join(a.unity, n)) != inv[n]]
    if changed:
        failures.append(f"Unity original cards changed: {changed}")
    zip_changed = [n for n in inv if md5(os.path.join(a.orig, n)) != inv[n]]
    if zip_changed:
        failures.append(f"extracted original cards changed: {zip_changed}")

    keys = ["file", "suit", "rank", "size", "mode", "corner_transparent", "body_opaque", "corner_px_diff_vs_original",
            "index_suit_detected", "index_symmetry_iou", "detected", "max_pip_offset_vs_original_px", "club_angles", "svg_size", "md5", "result"]
    with open(os.path.join(ROOT, "documentation", "validation_results.csv"), "w", newline="") as fh:
        w = csv.DictWriter(fh, keys, extrasaction="ignore")
        w.writeheader()
        w.writerows(rows)
    passed = sum(r["result"] == "PASS" for r in rows)
    print(f"cards checked: {len(rows)}  pass: {passed}  fail: {len(rows) - passed}")
    print(f"unique files: {len(hashes)}  svg sources: {len(svgs)}  originals in Unity unchanged: {not changed}  "
          f"originals from zip unchanged: {not zip_changed}")
    for f in failures:
        print("FAIL:", f)
    sys.exit(1 if failures else 0)


if __name__ == "__main__":
    main()
