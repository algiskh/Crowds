"""Blood stain decal atlas in the style of the merged blood pool (Docs/BloodPoolFeature.md).

The pool texture (BloodPool.BuildTexture) is a soft metaball field cut at a threshold with a short soft rim,
coloured from EdgeColor (thin blood) to CoreColor (deep blood). The stains here use the same field, threshold and
colours, so a pool that grows out of them reads as the same liquid.

Output: Assets/Sprites/Blood.png (4 x 4 atlas, 256 px cells, DecalsConfigHolder 'Blood': columns 4, rows 4)
  row 0: round splats      (a body + satellite drops)
  row 1: directional splashes (body at the back, a chain + spray toward +V: the bullet direction)
  row 2: lobed puddles     (several overlapping bodies)
  row 3: drip clusters     (a few medium drops + fine spray, no big body)
Usage: python ArtSource/make_blood_decals.py [--preview out.png]
"""
import math
import os
import sys

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "Sprites", "Blood.png")

CELL = 256
COLS, ROWS = 4, 4
# BloodPoolSettings.EdgeColor / CoreColor (sRGB values, the pool writes them straight into an sRGB texture).
EDGE = np.array([0.36, 0.015, 0.015])
CORE = np.array([0.20, 0.005, 0.005])
# BloodPool.BuildTexture: alpha = smoothstep over field 0.5..0.62, colour = edge→core over field 0.8..1.8.
ALPHA_FROM, ALPHA_TO = 0.5, 0.62
DEEP_FROM, DEEP_TO = 0.8, 1.8
MARGIN = 0.9  # content stays inside 0.9 of the half cell (bilinear bleed between cells)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


class Field:
    """Metaball field in cell space: coordinates -1..1 (x right, y up = +V)."""

    def __init__(self):
        s = (np.arange(CELL) + 0.5) / CELL * 2.0 - 1.0
        self.x, self.y = np.meshgrid(s, -s)  # image rows go down, +y is up
        self.f = np.zeros((CELL, CELL))

    def blob(self, cx, cy, r, w=1.0, sx=1.0, sy=1.0, angle=0.0):
        """Gaussian ball: the 0.56 iso line of w*exp(-d²/r²) sits at d ≈ 0.76 r for w = 1."""
        ca, sa = math.cos(angle), math.sin(angle)
        dx, dy = self.x - cx, self.y - cy
        u = (dx * ca + dy * sa) / sx
        v = (-dx * sa + dy * ca) / sy
        self.f += w * np.exp(-(u * u + v * v) / (r * r))

    def noise(self, rng, amount=0.12, scale=7.0):
        """Low-frequency wobble so rims aren't perfect circles (a sum of a few random sines)."""
        n = np.zeros_like(self.f)
        for _ in range(5):
            kx, ky = rng.normal(0, scale, 2)
            n += np.sin(self.x * kx + self.y * ky + rng.uniform(0, 6.283))
        self.f *= 1.0 + amount * n / 5.0 * np.clip(self.f, 0, 1.2)

    def rgba(self):
        d = np.sqrt(self.x ** 2 + self.y ** 2)
        f = self.f * smoothstep(1.0, 0.0, np.clip((d - MARGIN * 0.88) / (MARGIN * 0.12), 0, 1))
        a = smoothstep(ALPHA_FROM, ALPHA_TO, f)
        t = smoothstep(0.0, 1.0, np.clip((f - DEEP_FROM) / (DEEP_TO - DEEP_FROM), 0, 1))
        rgb = EDGE[None, None, :] * (1 - t[..., None]) + CORE[None, None, :] * t[..., None]
        # Transparent texels keep the edge colour: no dark fringe from bilinear filtering.
        out = np.dstack([rgb, a])
        return (np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)


def satellites(fld, rng, n, rmin, rmax, size, cone=None):
    for _ in range(n):
        ang = rng.uniform(0, 2 * math.pi) if cone is None else math.pi / 2 + rng.uniform(-cone, cone)
        dist = rng.uniform(rmin, rmax)
        cx, cy = math.cos(ang) * dist, math.sin(ang) * dist
        r = size * rng.uniform(0.5, 1.0) * (1.0 - 0.45 * dist / max(rmax, 1e-3))
        stretch = rng.uniform(1.0, 1.8)
        fld.blob(cx, cy, r, w=rng.uniform(0.9, 1.25), sx=1.0, sy=stretch, angle=ang - math.pi / 2)


def splat(rng):
    f = Field()
    body = rng.uniform(0.30, 0.38)
    f.blob(rng.uniform(-.04, .04), rng.uniform(-.04, .04), body, w=1.6)
    for _ in range(rng.integers(3, 6)):  # lobes on the body
        a = rng.uniform(0, 2 * math.pi)
        d = body * rng.uniform(0.6, 0.95)
        f.blob(math.cos(a) * d, math.sin(a) * d, body * rng.uniform(0.4, 0.6), w=1.0)
    for _ in range(rng.integers(5, 9)):  # fingers: thin streaks thrown out of the rim
        a = rng.uniform(0, 2 * math.pi)
        length = rng.uniform(0.12, 0.26)
        d = body * 0.8 + length * 0.5
        f.blob(math.cos(a) * d, math.sin(a) * d, rng.uniform(0.045, 0.07), w=1.15,
               sx=1.0, sy=length / 0.06, angle=a - math.pi / 2)
    satellites(f, rng, rng.integers(6, 12), 0.45, 0.82, 0.09)
    f.noise(rng, 0.2)
    return f


def splash(rng):
    f = Field()
    y0 = rng.uniform(-0.45, -0.35)
    f.blob(rng.uniform(-.03, .03), y0, rng.uniform(0.24, 0.3), w=1.7, sx=1.15, sy=0.9)
    # Chain of shrinking drops toward +y (the hit direction), slightly curved.
    x, y, r, bend = 0.0, y0, 0.2, rng.uniform(-0.06, 0.06)
    for i in range(rng.integers(4, 7)):
        y += r * rng.uniform(0.9, 1.25)
        x += bend + rng.uniform(-0.03, 0.03)
        r *= rng.uniform(0.68, 0.8)
        f.blob(x, y, r, w=1.2, sy=1.35)
    satellites(f, rng, rng.integers(7, 13), 0.15, 0.85, 0.085, cone=0.55)
    # Spray around the body's rim (thrown sideways on impact).
    for _ in range(rng.integers(2, 5)):
        a = rng.uniform(-0.4, 3.55)
        f.blob(math.cos(a) * 0.34, y0 + math.sin(a) * 0.3, 0.05 * rng.uniform(0.7, 1.2), w=1.1)
    f.noise(rng, 0.1)
    return f


def puddle(rng):
    f = Field()
    n = rng.integers(4, 7)
    stretch = rng.uniform(1.0, 1.6)  # whole puddle elongated along a random axis
    axis = rng.uniform(0, 3.14)
    for _ in range(n):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(0.15, 0.4)
        u, v = math.cos(a) * d * stretch, math.sin(a) * d / stretch
        cx, cy = u * math.cos(axis) - v * math.sin(axis), u * math.sin(axis) + v * math.cos(axis)
        f.blob(cx, cy, rng.uniform(0.16, 0.26), w=1.0,
               sx=rng.uniform(0.8, 1.3), sy=rng.uniform(0.8, 1.3), angle=rng.uniform(0, 3.14))
    satellites(f, rng, rng.integers(2, 6), 0.5, 0.8, 0.08)
    f.noise(rng, 0.22, 5.0)
    return f


def drips(rng):
    f = Field()
    for _ in range(rng.integers(3, 6)):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(0.0, 0.5)
        f.blob(math.cos(a) * d, math.sin(a) * d, rng.uniform(0.1, 0.17), w=rng.uniform(1.1, 1.5))
    satellites(f, rng, rng.integers(8, 15), 0.1, 0.85, 0.07)
    f.noise(rng, 0.1)
    return f


def build(seed=7):
    rng = np.random.default_rng(seed)
    atlas = np.zeros((CELL * ROWS, CELL * COLS, 4), np.uint8)
    atlas[..., 0:3] = (EDGE * 255).astype(np.uint8)
    makers = [splat, splash, puddle, drips]
    for row, make in enumerate(makers):
        for col in range(COLS):
            cell = make(rng).rgba()
            # Atlas row 0 = top of the image. DecalConfig cells are picked at random, so the order doesn't matter.
            atlas[row * CELL:(row + 1) * CELL, col * CELL:(col + 1) * CELL] = cell
    return atlas


def main():
    atlas = build()
    Image.fromarray(atlas, "RGBA").save(OUT)
    print("wrote", OUT, atlas.shape)
    if "--preview" in sys.argv:
        path = sys.argv[sys.argv.index("--preview") + 1]
        a = atlas.astype(float) / 255
        bg = np.full(a.shape[:2] + (3,), 0.55)  # concrete-ish grey
        bg[(np.indices(a.shape[:2]).sum(0) // 64) % 2 == 0] = 0.6
        rgb = a[..., :3] * a[..., 3:] + bg * (1 - a[..., 3:])
        Image.fromarray((rgb * 255).astype(np.uint8)).save(path)
        print("preview", path)


if __name__ == "__main__":
    main()
