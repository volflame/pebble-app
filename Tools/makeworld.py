"""Builds a bigger zen-garden picture for the 2D 'my garden' from the pieces of Figma's one-screen garden:
flat sand, raked wavy lines, rings around each rock, and the complete rocks (with their shadows) cut out of it."""
import math
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

SRC = '/mnt/user-data/uploads/PebbleApp/Assets/Figma/Mid-Fi--Copy/images/img-1xncoub0e0daco1kqg53b12ldzjd-360114.png'
SAND, RIPPLE = (228, 209, 139), (249, 231, 151)
W, H = 2412, 3496          # 3 x 2 phone screens at 2x (1206 x 1748 pt)
SS = 2                      # supersampling for smooth lines

src = Image.open(SRC).convert('RGBA')
im = np.array(src.convert('RGB')).astype(float)
s, r = np.array(SAND, float), np.array(RIPPLE, float)
d = r - s
t = np.clip(((im - s) @ d) / (d @ d), 0, 1)
dist = np.linalg.norm(im - (s + t[..., None] * d), axis=2)
lab, _ = ndimage.label(dist > 14)
objs = ndimage.find_objects(lab)

def sprite(i):
    ys, xs = objs[i - 1]
    crop = np.array(src)[ys, xs].copy()
    m = ndimage.binary_dilation(lab[ys, xs] == i, iterations=3)
    a = np.clip((dist[ys, xs] - 6) / 20, 0, 1)
    crop[..., 3] = (np.where(m, a, 0) * 255).astype(np.uint8)
    return Image.fromarray(crop)

BASIN, FLAT, TALL = sprite(2), sprite(5), sprite(7)

# (sprite, centre x, centre y, scale), in world px
ROCKS = [
    (BASIN, 470, 400, 1.0),
    (TALL, 1960, 760, 0.85),
    (FLAT, 560, 1520, 0.85),
    (FLAT, 1830, 2080, 1.0),
    (TALL, 760, 2700, 0.72),
    (FLAT, 1980, 3120, 0.8),
    (FLAT, 1180, 560, 0.62),
]

big = Image.new('RGB', (W * SS, H * SS), SAND)
dr = ImageDraw.Draw(big)
lw, gap = 14 * SS, 62 * SS

# Raked lines: gentle waves across the whole garden.
for k, y0 in enumerate(range(-200 * SS, (H + 200) * SS, gap)):
    phase = k * 0.35
    pts = [(x, y0 + 30 * SS * math.sin(2 * math.pi * x / (1100 * SS) + phase)) for x in range(-20 * SS, (W + 20) * SS, 8 * SS)]
    dr.line(pts, fill=RIPPLE, width=lw, joint='curve')

# Around each rock: clear the sand, then rake rings.
for spr, cx, cy, sc in ROCKS:
    w, h = spr.width * sc, spr.height * sc
    rx, ry = w * 0.5 + 40, h * 0.42 + 30
    rings = 4
    ex, ey = (rx + rings * 44) * SS, (ry + rings * 44 * 0.8) * SS
    dr.ellipse([cx * SS - ex - lw, cy * SS - ey - lw, cx * SS + ex + lw, cy * SS + ey + lw], fill=SAND)
    for n in range(rings):
        ax, ay = (rx + n * 44) * SS, (ry + n * 44 * 0.8) * SS
        dr.ellipse([cx * SS - ax, cy * SS - ay, cx * SS + ax, cy * SS + ay], outline=RIPPLE, width=lw)

world = big.resize((W, H), Image.LANCZOS).convert('RGBA')
for spr, cx, cy, sc in ROCKS:
    s2 = spr.resize((round(spr.width * sc), round(spr.height * sc)), Image.LANCZOS)
    world.alpha_composite(s2, (round(cx - s2.width / 2), round(cy - s2.height / 2)))
world.convert('RGB').save('garden-world.png', optimize=True)
world.resize((W // 6, H // 6)).save('preview.png')
print(world.size)
