"""Usage: python3 makepond.py <figma pond png> [out.png]
Builds a bigger pond garden for the 2D 'you & Sam' garden from the pieces of Figma's one-screen pond (19):
grass with darker meadows, four ponds with their light ripples, and the rocks and reeds cut out of it.
Prints the pebble spots (points), on grass clear of water, rocks and reeds, nearest the middle first."""
import math, sys, json
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy import ndimage

SRC = sys.argv[1]  # Figma's 19 pond: Assets/Figma/Mid-Fi--Copy/images/img-1hyw4le0vudzcm1xc5w0p1os1nsf-99361.png
OUT = sys.argv[2] if len(sys.argv) > 2 else 'pond-world.png'
GRASS, MEADOW, WATER, RIPPLE, BANK = (169, 192, 103), (141, 183, 94), (106, 175, 143), (115, 185, 153), (118, 151, 111)
W, H = 2412, 3496          # 3 x 2 phone screens at 2x (1206 x 1748 pt)
SS = 2
rng = np.random.default_rng(7)

src = Image.open(SRC).convert('RGBA')
a = np.array(src.convert('RGB')).astype(int)
def near(c, tol=10): return np.abs(a - np.array(c)).sum(axis=2) <= tol
plain = near(GRASS) | near(MEADOW) | near(WATER) | near(RIPPLE)
lab, n = ndimage.label(ndimage.binary_opening(~plain, iterations=1))
objs = ndimage.find_objects(lab)
sizes = ndimage.sum(np.ones_like(lab), lab, range(1, n + 1))
order = np.argsort(-sizes)
sprites = []
for k in order[:8]:
    i = k + 1
    ys, xs = objs[k]
    if sizes[k] < 400: continue
    crop = np.array(src)[ys, xs].copy()
    m = ndimage.binary_dilation(lab[ys, xs] == i, iterations=2)
    crop[..., 3] = np.where(m, 255, 0).astype(np.uint8)
    sprites.append((Image.fromarray(crop), (xs.start, ys.start, xs.stop - xs.start, ys.stop - ys.start), int(sizes[k])))
for s, box, size in sprites: print('sprite', box, size, file=sys.stderr)

def blob(cx, cy, rx, ry, wob, seed, n=180):
    r = np.random.default_rng(seed)
    ph = r.uniform(0, 2 * math.pi, 4)
    pts = []
    for t in np.linspace(0, 2 * math.pi, n, endpoint=False):
        k = 1 + wob * (0.55 * math.sin(2 * t + ph[0]) + 0.3 * math.sin(3 * t + ph[1]) + 0.15 * math.sin(5 * t + ph[2]))
        pts.append(((cx + rx * k * math.cos(t)) * SS, (cy + ry * k * math.sin(t)) * SS))
    return pts

big = Image.new('RGB', (W * SS, H * SS), GRASS)
dr = ImageDraw.Draw(big)
# Darker meadows sweeping in from the edges (like Figma's top-left and bottom curves).
for cx, cy, rx, ry, seed in [(-150, 250, 600, 560, 1), (2550, 1600, 600, 800, 2), (400, 3650, 1100, 420, 3),
                              (2300, -100, 650, 380, 4), (-250, 2300, 520, 560, 5), (1350, 2250, 300, 200, 6)]:
    dr.polygon(blob(cx, cy, rx, ry, 0.12, seed), fill=MEADOW)

PONDS = [(700, 1250, 360, 430, 11), (1880, 700, 240, 200, 12), (1800, 2750, 300, 240, 13), (520, 3050, 220, 170, 14)]
water = Image.new('L', (W * SS, H * SS), 0)
wd = ImageDraw.Draw(water)
for cx, cy, rx, ry, seed in PONDS:
    # a dark bank just above the water, then the water
    dr.polygon(blob(cx, cy - 14, rx + 6, ry + 4, 0.16, seed), fill=BANK)
    dr.polygon(blob(cx, cy, rx, ry, 0.16, seed), fill=WATER)
    wd.polygon(blob(cx, cy, rx, ry, 0.16, seed), fill=255)
    # light ripples
    r = np.random.default_rng(seed + 100)
    for _ in range(max(2, int(rx * ry / 40000))):
        ang = r.uniform(0, 2 * math.pi); d = r.uniform(0.15, 0.6)
        x, y = cx + rx * d * math.cos(ang), cy + ry * d * math.sin(ang)
        L, T = r.uniform(40, 110), r.uniform(9, 16)
        dr.rounded_rectangle([(x - L) * SS, (y - T) * SS, (x + L) * SS, (y + T) * SS], radius=T * SS, fill=RIPPLE)

world = big.resize((W, H), Image.LANCZOS).convert('RGBA')
water = np.array(water.resize((W, H), Image.LANCZOS)) > 128

# Rocks and reeds on the banks (sprite index, centre x, centre y, scale), in world px.
busy = np.zeros((H, W), bool)
PLACES = [(0, 760, 815, 1.1), (2, 1070, 1180, 1.0), (1, 430, 1620, 1.0), (3, 430, 900, 1.0),
          (0, 1700, 520, 0.8), (3, 2090, 560, 0.9), (2, 2090, 2660, 0.9), (3, 1520, 2600, 1.0),
          (1, 330, 3000, 0.8), (0, 730, 2870, 0.7), (0, 1560, 1640, 0.55)]
for idx, cx, cy, sc in PLACES:
    if idx >= len(sprites): continue
    spr = sprites[idx][0]
    s2 = spr.resize((round(spr.width * sc), round(spr.height * sc)), Image.LANCZOS)
    x0, y0 = round(cx - s2.width / 2), round(cy - s2.height / 2)
    world.alpha_composite(s2, (x0, y0))
    m = np.array(s2)[..., 3] > 0
    ys, xs = np.nonzero(m)
    ys, xs = ys + y0, xs + x0
    ok = (ys >= 0) & (ys < H) & (xs >= 0) & (xs < W)
    busy[ys[ok], xs[ok]] = True

world.convert('RGB').save(OUT, optimize=True)
world.resize((W // 6, H // 6)).save('preview.png')

# Pebble spots (points): staggered grid, a pebble's footprint (104 x 90 pt, with a margin) clear of water and rocks.
blocked = ndimage.binary_dilation(busy | water, iterations=24)
StepX, StepY, Side, Top, Bottom = 150, 125, 75, 150, 130
spots = []
row = 0
while Top + row * StepY <= H / 2 - Bottom:
    y = Top + row * StepY
    x = Side + (StepX / 2 if row % 2 else 0)
    while x <= W / 2 - Side:
        px, py = int(x * 2), int(y * 2)
        fx, fy = 52 * 2, 45 * 2
        if not blocked[max(0, py - fy):py + fy, max(0, px - fx):px + fx].any():
            spots.append((x, y))
        x += StepX
    row += 1
mid = (W / 4, H / 4 - 60)
spots.sort(key=lambda p: ((p[0] - mid[0]) ** 2 + (p[1] - mid[1]) ** 2, math.atan2(p[1] - mid[1], p[0] - mid[0])))
print(json.dumps(spots))
