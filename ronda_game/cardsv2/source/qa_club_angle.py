"""Lean of each green club blob from vertical (degrees, + = head leans right), via PCA of its pixels."""
import sys, math, numpy as np
from PIL import Image

def blobs(mask):
    # simple flood-fill labelling (4-connectivity)
    h, w = mask.shape; lab = np.zeros((h, w), int); n = 0
    for y, x in zip(*np.nonzero(mask)):
        if lab[y, x]: continue
        n += 1; stack = [(y, x)]; lab[y, x] = n
        while stack:
            cy, cx = stack.pop()
            for dy, dx in ((1,0),(-1,0),(0,1),(0,-1)):
                ny, nx = cy+dy, cx+dx
                if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not lab[ny, nx]:
                    lab[ny, nx] = n; stack.append((ny, nx))
    return lab, n

for path in sys.argv[1:]:
    a = np.asarray(Image.open(path).convert('RGB')).astype(int)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    green = (g > r + 25) & (g > b + 5) & (g < 230)
    lab, n = blobs(green)
    out = []
    for k in range(1, n + 1):
        ys, xs = np.nonzero(lab == k)
        if len(ys) < 1500: continue          # ignore small index pips
        x, y = xs - xs.mean(), ys - ys.mean()
        cov = np.cov(np.vstack([x, y]))
        ev, evec = np.linalg.eigh(cov)
        vx, vy = evec[:, 1]
        ang = math.degrees(math.atan2(vx, -vy))   # angle from 'up'
        if ang > 90: ang -= 180
        if ang < -90: ang += 180
        # head = wider end: compare spread at the two ends along the axis
        t = x * vx + y * vy; s = -x * vy + y * vx
        top, bot = s[t < np.percentile(t, 25)].std(), s[t > np.percentile(t, 75)].std()
        out.append(round(ang, 1))
    print(path.split('/')[-1], 'clubs:', len(out), 'lean deg:', out)
