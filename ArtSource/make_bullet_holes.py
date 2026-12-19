"""Bullet holes for walls: Assets/Textures/Bullet_Holes.png, 256², alpha, an atlas of 2 × 2 different holes.

Run from the repo root:  py -I ArtSource/make_bullet_holes.py
Each hole: black middle, a ragged lip (lit from above), chipped paint around it, a few short cracks, soot.
Used by BulletMarks (Tools ▸ Crowds ▸ Content ▸ Build Bullet Marks).
"""
import math
import random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

CELL, SS = 128, 4


def blob(rnd, r, rough, n=26):
    """A closed ragged outline round the centre of the cell."""
    c = CELL * SS / 2
    return [(c + math.cos(2 * math.pi * k / n) * r * SS * (d := 1 + rnd.uniform(-rough, rough)),
             c + math.sin(2 * math.pi * k / n) * r * SS * d) for k in range(n)]


def hole(seed):
    rnd = random.Random(seed)
    size = CELL * SS
    c = size / 2

    def mask(draw, blur=0.0):
        im = Image.new("L", (size, size), 0)
        draw(ImageDraw.Draw(im))
        return np.asarray(im.filter(ImageFilter.GaussianBlur(blur * SS)) if blur else im, dtype=np.float32) / 255

    def cracks(d):
        for _ in range(rnd.randint(3, 5)):
            a, at = rnd.uniform(0, 2 * math.pi), [(c, c)]
            for step in range(1, 5):
                a += rnd.uniform(-0.35, 0.35)
                r = step * rnd.uniform(8, 11) * SS
                at.append((c + math.cos(a) * r, c + math.sin(a) * r))
            d.line(at, fill=255, width=int(1.6 * SS))

    soot = mask(lambda d: d.polygon(blob(rnd, 34, 0.2), fill=255), 8) * 0.5
    crack = mask(cracks, 0.4) * 0.8
    chip = mask(lambda d: d.polygon(blob(rnd, 27, 0.24), fill=255), 0.5)
    lip = mask(lambda d: d.polygon(blob(rnd, 17, 0.12), fill=255), 0.5)
    core = mask(lambda d: d.polygon(blob(rnd, 12.5, 0.1), fill=255), 0.6)

    y = np.linspace(-1, 1, size, dtype=np.float32)[:, None, None]
    rgb = np.full((size, size, 3), 22, dtype=np.float32)
    alpha = np.maximum(soot, crack)
    light = 1 + 1.1 * y * (CELL / 64)  # the lower lip catches the light, the upper one is in the shade
    for m, colour in ((chip, np.array([104, 100, 94.]) * np.clip(light, 0.75, 1.25)), (lip, np.array([150, 147, 140.]) * np.clip(light, 0.45, 1.4)),
                      (core, np.array([5, 5, 6.]) * np.ones_like(y))):
        rgb = rgb * (1 - m[..., None]) + colour * m[..., None]
        alpha = np.maximum(alpha, m)
    out = np.dstack([rgb, alpha * 255]).clip(0, 255).astype(np.uint8)
    return Image.fromarray(out, "RGBA").resize((CELL, CELL), Image.LANCZOS)


sheet = Image.new("RGBA", (CELL * 2, CELL * 2))
for i in range(4):
    sheet.paste(hole(11 + i), (i % 2 * CELL, i // 2 * CELL))
sheet.save("Assets/Textures/Bullet_Holes.png")
