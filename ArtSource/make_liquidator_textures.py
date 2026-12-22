"""Liquidator textures (T-024, M-01) from the ordered GLB: 1024 base colour + visor emission.

Run from the project root: python ArtSource/make_liquidator_textures.py
Fills the black gaps of the atlas (they bleed into the seams in mips), removes the dark speck on the
back of the hood, straightens the ragged visor edge. The visor border runs across triangles, so the
glow is an emission map and not a second material.
"""
import io
import json
import os
import struct

import numpy as np
from PIL import Image, ImageFilter

SRC = "ArtSource/Models/Liquidator/Liquidator.glb"
OUT = "Assets/Model/Liquidator"
CYAN = (40, 225, 255)
SPECK = (505, 630, 565, 690)  # x0, y0, x1, y1 in the 2048 atlas


def load():
    b = open(SRC, "rb").read()
    n = struct.unpack("<I", b[12:16])[0]
    j = json.loads(b[20:20 + n])
    v = j["bufferViews"][j["images"][0]["bufferView"]]
    o = 28 + n + v.get("byteOffset", 0)
    return np.asarray(Image.open(io.BytesIO(b[o:o + v["byteLength"]])).convert("RGB")).astype(np.float32)


def fill(a, hole, steps):
    """Grow the known texels into the holes, one ring per step."""
    a, known = a.copy(), ~hole
    for _ in range(steps):
        if known.all():
            break
        s, c = np.zeros_like(a), np.zeros(known.shape, np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            k = np.roll(known, (dy, dx), (0, 1))
            s += np.roll(a, (dy, dx), (0, 1)) * k[..., None]
            c += k
        new = ~known & (c > 0)
        a[new] = s[new] / c[new][:, None]
        known |= new
    return a


a = load()
assert a.shape[:2] == (2048, 2048), a.shape
gap = a.max(2) == 0

speck = np.zeros(gap.shape, bool)
x0, y0, x1, y1 = SPECK
speck[y0:y1, x0:x1] = a[y0:y1, x0:x1, 0] < 200
grown = np.asarray(Image.fromarray(speck).convert("L").filter(ImageFilter.MaxFilter(9))) > 0
a = fill(a, grown, 80)
a = fill(a, gap, 32)

# Visor: saturated cyan, edge smoothed by blur + soft threshold.
raw = (a[..., 2] > 110) & (a[..., 2] - a[..., 0] > 50)
soft = np.asarray(Image.fromarray(raw).convert("L").filter(ImageFilter.GaussianBlur(5))).astype(np.float32) / 255
mask = np.clip((soft - 0.5) * 5 + 0.5, 0, 1)
near = np.asarray(Image.fromarray(raw).convert("L").filter(ImageFilter.MaxFilter(9))) > 0
rim = near & (a[..., 2] - a[..., 0] > 8)  # leftover cyan fringe on the black mask
a[rim] = (20, 22, 22)
a = a * (1 - mask[..., None]) + np.array(CYAN, np.float32) * mask[..., None]
glow = np.array(CYAN, np.float32) * mask[..., None]

os.makedirs(OUT, exist_ok=True)
for name, img, kw in (("Liquidator_BaseColor.jpg", a, dict(quality=93, subsampling=0)), ("Liquidator_Emission.png", glow, {})):
    Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS).save(f"{OUT}/{name}", **kw)
print("speck", int(speck.sum()), "visor", int(raw.sum()))
