#!/usr/bin/env python3
"""Technical checks for the UI V2 prototypes (reads the exported PNGs only).

  python3 qa_ui_v2.py --assets <project>/Assets/Zellige/Resources/Zellige/UI
"""
import argparse
import os
import sys

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
# name: (path, expected size, 9-slice border L,B,R,T or None, replaces current sprite?)
SPEC = {
    "ui_panel": ("panel/ui_panel.png", (160, 160), (48, 48, 48, 48), True),
    "ui_dialog": ("dialog/ui_dialog.png", (256, 256), (72, 72, 72, 72), True),
    "ui_dialog_divider": ("dialog/ui_dialog_divider.png", (480, 24), (64, 0, 64, 0), False),
    "ui_dialog_crest": ("dialog/ui_dialog_crest.png", (240, 112), None, False),
    "ui_pattern_zellige": ("panel/ui_pattern_zellige.png", (120, 120), None, False),
}


def opaque_box(a, thr=200):
    ys, xs = np.nonzero(a[..., 3] >= thr)
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--assets", required=True)
    args = ap.parse_args()
    fails = []
    for name, (rel, size, border, replaces) in SPEC.items():
        im = Image.open(os.path.join(ROOT, rel))
        a = np.asarray(im).astype(int)
        # compare what is composited on screen: premultiplied colour (near-transparent shadow pixels
        # carry meaningless 8-bit colour jitter in straight alpha)
        pm = np.concatenate([a[..., :3] * a[..., 3:] // 255, a[..., 3:]], axis=-1)
        line = [f"{name:20s} {im.size[0]}x{im.size[1]} {im.mode}"]
        if im.size != size or im.mode != "RGBA":
            fails.append(f"{name}: size/mode {im.size} {im.mode}")
        al = a[..., 3]
        line.append(f"alpha: 0={int((al == 0).sum())} partial={int(((al > 0) & (al < 255)).sum())} opaque={int((al == 255).sum())}")
        if border:
            L, B, R, T = border
            H, W = al.shape
            # rows of the top/bottom edge slices and of the centre must not change along x
            mid = pm[:, L:W - R]
            dx = int(np.abs(np.diff(mid, axis=1)).max())
            line.append(f"max change along x in stretched columns: {dx}")
            if dx > 1:
                fails.append(f"{name}: stretched columns vary along x ({dx})")
            if T or B:
                # left/right edge slices may only change along y smoothly (body and rim gradients stretch
                # cleanly); a step of more than 3 levels between rows means a shape leaked into the slice
                rows = pm[T:H - B]
                edge = np.abs(np.diff(rows[:, :L], axis=0)).max(axis=1)
                cen = np.abs(np.diff(rows[:, L:W - R], axis=0)).max(axis=1)
                dy = int((edge - cen).max())
                line.append(f"max extra change along y in left/right edge rows: {dy}")
                if dy > 3:
                    fails.append(f"{name}: edge rows vary along y beyond the body gradient ({dy})")
        if name == "ui_pattern_zellige":
            seam = max(int(np.abs(a[:, 0] - a[:, -1]).max()), int(np.abs(a[0] - a[-1]).max()))
            wrap = np.concatenate([a, a], axis=1)
            jump = int(np.abs(np.diff(wrap[:, 118:122], axis=1)).max())
            inner = int(np.abs(np.diff(a[:, 50:54], axis=1)).max())
            line.append(f"seam check: wrap jump {jump} vs interior {inner}")
            if jump > inner + 8:
                fails.append(f"{name}: visible seam")
        if replaces:
            cur = np.asarray(Image.open(os.path.join(args.assets, name + ".png"))).astype(int)
            bc, bv = opaque_box(cur), opaque_box(a)
            line.append(f"visible body box current {bc} vs V2 {bv}")
            if max(abs(p - q) for p, q in zip(bc, bv)) > 2:
                fails.append(f"{name}: visible body box moved {bc} -> {bv}")
        print("\n    ".join(line))
    for f in fails:
        print("FAIL:", f)
    print("RESULT:", "PASS" if not fails else f"{len(fails)} FAIL")
    sys.exit(1 if fails else 0)


if __name__ == "__main__":
    main()
