"""Vehicle detail atlas (Docs/VehiclesFeature.md): headlights, taillights, grilles, markers and licence plates for the
street vehicles, drawn procedurally (no brands). Writes into Assets/Textures/Vehicles/:

  VehicleDetails_Albedo.png    colour (sRGB)
  VehicleDetails_MS.png        metallic in R, smoothness in A (linear)
  VehicleDetails_Emission.png  glow mask of the lamps (the material's Emission map, off until enabled)
  VehicleDetails_Layout.txt    "<id> x y w h" per item, pixels, top-left origin (read by VehicleMeshKit)
  VehicleDetails_Rims.png/.txt rim library (RIM_PX squares, left to right): wheel rims cropped from Assets/REFs/Vehicles/wheel*.jpg
                               (+ drawn military rims after hmmwv_wheel_scheme.png); the builder copies the variant's
                               choice into the "rim" item, which the flat textured wheel discs sample
  VehicleDetails_Rust.png      the rust_* items with alpha (rest transparent): VehicleMesh.PaletteMaterial lays them
                               over each variant's Paint colour (or leaves plain paint when the variant has no rust),
                               so a rust decal quad on a painted face reads as rust on that paint — still one material

Rust comes from the Assets/REFs/Textures/rusty_* pictures, whose "transparency" is a baked grey/white checkerboard: it is keyed
out (neutral light pixels → transparent, coloured or dark → kept).

The bottom-left 128x128 block is left empty: VehicleBuilder paints each variant's palette swatches there when it
composites Palettes/Veh_<Prefab>_Albedo/_MS.png. Edit the PNGs freely (keep the item rectangles), then run
Tools > Crowds > Build Street Vehicle Models Only. Re-running THIS script overwrites the PNGs (your edits are lost).

    python ArtSource/make_vehicle_details.py
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SIZE = 512
PALETTE = 128            # reserved block (bottom-left), 8x8 slots of 16 px
PAD = 4                  # edge-replicated padding around every item (bilinear / mip bleeding)
DENSITY = 180            # px per metre
SS = 4                   # supersampling for anti-aliasing
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Textures", "Vehicles")

# ------------------------------------------------------------------ materials: (albedo, metallic, smoothness, emission)
CHROME = ((206, 209, 214), 0.85, 0.8, (0, 0, 0))
CHROME_DK = ((150, 153, 158), 0.8, 0.7, (0, 0, 0))
BLACK = ((16, 16, 18), 0.0, 0.3, (0, 0, 0))
PLASTIC = ((34, 35, 38), 0.0, 0.25, (0, 0, 0))
MESH_DK = ((8, 8, 9), 0.0, 0.1, (0, 0, 0))
LENS = ((236, 236, 226), 0.0, 0.95, (255, 244, 214))
LENS_EDGE = ((196, 198, 196), 0.5, 0.9, (150, 144, 126))
REFLECT = ((170, 172, 172), 0.7, 0.85, (200, 192, 170))
RED = ((168, 18, 20), 0.0, 0.9, (255, 24, 16))
RED_DK = ((112, 10, 12), 0.0, 0.85, (150, 12, 8))
AMBER = ((238, 138, 22), 0.0, 0.9, (255, 140, 24))
REVERSE = ((222, 222, 218), 0.0, 0.9, (0, 0, 0))
PLATE = ((236, 236, 230), 0.0, 0.3, (0, 0, 0))
PLATE_INK = ((24, 40, 96), 0.0, 0.3, (0, 0, 0))
PLATE_RED = ((168, 30, 36), 0.0, 0.3, (0, 0, 0))
OLIVE_DK = ((40, 45, 28), 0.05, 0.2, (0, 0, 0))


class Layers:
    """Albedo / MS / emission painted together, supersampled."""

    def __init__(self, w, h):
        self.w, self.h = w * SS, h * SS
        self.a = Image.new("RGB", (self.w, self.h), BLACK[0])
        self.m = Image.new("RGBA", (self.w, self.h), (0, 0, 0, int(0.3 * 255)))
        self.e = Image.new("RGB", (self.w, self.h), (0, 0, 0))
        self.da, self.dm, self.de = ImageDraw.Draw(self.a), ImageDraw.Draw(self.m), ImageDraw.Draw(self.e)

    def _box(self, box):  # box in 0..1 of the item, y down
        x0, y0, x1, y1 = box
        return [x0 * self.w, y0 * self.h, x1 * self.w - 1, y1 * self.h - 1]

    def _fill(self, mat):
        col, met, smo, em = mat
        return col, (int(met * 255), 0, 0, int(smo * 255)), em

    def rect(self, box, mat, radius=0.0):
        a, m, e = self._fill(mat)
        b = self._box(box)
        r = radius * min(self.w, self.h)
        for d, c in ((self.da, a), (self.dm, m), (self.de, e)):
            if r > 0:
                d.rounded_rectangle(b, r, fill=c)
            else:
                d.rectangle(b, fill=c)

    def ellipse(self, box, mat):
        a, m, e = self._fill(mat)
        b = self._box(box)
        for d, c in ((self.da, a), (self.dm, m), (self.de, e)):
            d.ellipse(b, fill=c)

    def circle(self, cx, cy, r, mat):
        """Circle in item units: centre (cx, cy) in 0..1, radius as a fraction of the item height."""
        rx = r * self.h / self.w
        self.ellipse((cx - rx, cy - r, cx + rx, cy + r), mat)

    def polygon(self, pts, mat):
        a, m, e = self._fill(mat)
        p = [(x * self.w, y * self.h) for x, y in pts]
        for d, c in ((self.da, a), (self.dm, m), (self.de, e)):
            d.polygon(p, fill=c)

    def text(self, cx, cy, txt, height, mat, font="arialbd.ttf"):
        a, m, e = self._fill(mat)
        f = ImageFont.truetype(font, int(height * self.h))
        for d, c in ((self.da, a), (self.dm, m), (self.de, e)):
            d.text((cx * self.w, cy * self.h), txt, fill=c, font=f, anchor="mm")

    def done(self, w, h):
        return (self.a.resize((w, h), Image.LANCZOS), self.m.resize((w, h), Image.LANCZOS),
                self.e.resize((w, h), Image.LANCZOS))


# ------------------------------------------------------------------ rust (Assets/REFs/Textures/rusty_*)

REFS = os.path.join(os.path.dirname(__file__), "..", "Assets", "REFs")


def ref(name):
    """Path of a reference picture by file name, whichever topic folder of Assets/REFs it lies in."""
    for folder, _, files in os.walk(REFS):
        if name in files:
            return os.path.join(folder, name)
    raise FileNotFoundError(f"{name} not found under {REFS}")



def keyed(name):
    """RGB (0..1) + alpha of a rusty_* ref: the baked checkerboard (neutral greys ≈200/230/255) is keyed out."""
    a = np.asarray(Image.open(ref(name)).convert("RGB"), dtype=np.float32)
    mx, mn = a.max(-1), a.min(-1)
    al = np.maximum(np.clip((mx - mn - 10) / 25, 0, 1), np.clip((185 - mn) / 45, 0, 1))
    m = Image.fromarray((al * 255).astype(np.uint8))
    m = m.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(5))  # close pinholes, eat the light fringe
    m = m.filter(ImageFilter.GaussianBlur(0.8))
    return a / 255, np.asarray(m, dtype=np.float32) / 255


def to_rgba(rgb, al, w, h):
    """Premultiplied resize (no light fringe from the keyed-out background), back to straight alpha."""
    pre = np.dstack([rgb * al[..., None], al])
    img = Image.fromarray((np.clip(pre, 0, 1) * 255).astype(np.uint8), "RGBA").resize((w, h), Image.LANCZOS)
    p = np.asarray(img, dtype=np.float32) / 255
    a = p[..., 3:4]
    rgb = np.where(a > 1e-3, p[..., :3] / np.maximum(a, 1e-3), 0)
    return np.dstack([np.clip(rgb, 0, 1), a])


def border_fade(h, w, frac=0.08):
    """Alpha falloff toward the crop border (a blob cut by the crop fades out instead of ending on a straight line)."""
    y = np.minimum(np.arange(h), np.arange(h)[::-1]) / (h * frac)
    x = np.minimum(np.arange(w), np.arange(w)[::-1]) / (w * frac)
    return np.clip(np.minimum(y[:, None], x[None, :]), 0, 1)


_SPOTS = None


def rust_spot(box, darken=0.88):
    """A rust blob cropped from rusty_spots.jpg (box in 0..1 of the picture)."""
    def make(w, h):
        global _SPOTS
        if _SPOTS is None:
            _SPOTS = keyed("rusty_spots.jpg")
        rgb, al = _SPOTS
        H, W = al.shape
        x0, y0, x1, y1 = (int(box[0] * W), int(box[1] * H), int(box[2] * W), int(box[3] * H))
        c, a = rgb[y0:y1, x0:x1] * darken, al[y0:y1, x0:x1] * border_fade(y1 - y0, x1 - x0)
        return to_rgba(c, a, w, h)
    return make


def seamless_x(rgba, overlap=0.18):
    """Wraps along X: the ends cross-fade with the opposite ends (strips repeat along a sill)."""
    w = rgba.shape[1]
    n = int(w * overlap)
    out = rgba[:, : w - n].copy()
    t = np.linspace(0, 1, n)[None, :, None]
    out[:, :n] = rgba[:, :n] * t + rgba[:, w - n:] * (1 - t)
    return out


def rust_fill(w, h, darken):
    """Flaky rust texture (the fully opaque middle of the big blob in rusty_spots.jpg), seamless along X."""
    global _SPOTS
    if _SPOTS is None:
        _SPOTS = keyed("rusty_spots.jpg")
    rgb, _ = _SPOTS
    H, W = rgb.shape[:2]
    crop = rgb[int(0.2 * H):int(0.36 * H), int(0.36 * W):int(0.62 * W)] * darken
    tile = np.asarray(Image.fromarray((np.clip(crop, 0, 1) * 255).astype(np.uint8))
                      .resize((int(h * crop.shape[1] / crop.shape[0]), h), Image.LANCZOS), dtype=np.float32) / 255
    tile = seamless_x(np.dstack([tile, np.ones(tile.shape[:2])]))[..., :3]
    reps = int(np.ceil(w / tile.shape[1])) + 1
    return np.tile(tile, (1, reps, 1))[:, :w]


def ragged(w, h, rise, rough, seed):
    """Alpha rising from the bottom: 1 below a ragged line at `rise` (0..1 of the height, periodic along X), soft
    above it, with a few rust bubbles above the line."""
    rng = np.random.default_rng(seed)
    x = np.arange(w) / w
    line = np.full(w, rise)
    for k, amp in ((2, 0.35), (5, 0.25), (11, 0.2), (23, 0.12), (47, 0.08)):
        line += rough * amp * np.sin(2 * np.pi * (k * x + rng.random()))
    y = 1 - (np.arange(h) + 0.5) / h                       # 0 at the bottom row, 1 at the top
    al = np.clip((line[None, :] - y[:, None]) * h / 2.5 + 0.5, 0, 1)
    for _ in range(int(w / 25)):                           # bubbles: small blisters just above the line
        cx = rng.integers(0, w)
        cy = (1 - min(0.95, line[cx] + rng.uniform(0.04, 0.2))) * h
        r = rng.uniform(1.2, 2.8)
        yy, xx = np.ogrid[:h, :w]
        dx = np.minimum(np.abs(xx - cx), w - np.abs(xx - cx))
        al = np.maximum(al, np.clip(r - np.sqrt(dx ** 2 + (yy - cy) ** 2), 0, 1))
    return al


def rust_edge(rise, rough, darken, seed):
    """Rust along a bottom edge (sills, bed and door bottoms): flaky rust fill under a ragged line rising from the
    bottom, the dark grime + drips of rusty_edge1 at the very bottom. Seamless along X (strips chain along a sill)."""
    def make(w, h):
        fill = rust_fill(w, h, darken)
        al = ragged(w, h, rise, rough, seed)
        g_rgb, g_al = keyed("rusty_edge1.png")
        g_rgb, g_al = g_rgb[30:], g_al[30:]                  # skip the empty top rows of the picture
        grime = seamless_x(to_rgba(g_rgb, g_al, int(w / (1 - 0.18)) + 1, h))[:, :w]
        ga = grime[..., 3:4] * 0.85
        rgb = fill * (1 - ga) + grime[..., :3] * ga
        return np.dstack([rgb, np.maximum(al, grime[..., 3])])
    return make


# ------------------------------------------------------------------ shared lamp pieces

# ------------------------------------------------------------------ wheel rims (Assets/REFs/Vehicles/wheel*.jpg, hmmwv scheme)

RIM_PX = 64              # atlas item "rim" and every picture of the rim library
TIRE = np.array([0.07, 0.07, 0.068])
HOLE = np.array([0.05, 0.05, 0.055])   # dark drum behind the openings of a rim


def _disc(rgb):
    """Square RIM_PX picture: rgb outside the inscribed circle becomes tyre black (the disc edge of the mesh)."""
    n = rgb.shape[0]
    yy, xx = np.mgrid[0:n, 0:n]
    d = np.hypot(xx - (n - 1) / 2, yy - (n - 1) / 2) / (n / 2)
    edge = np.clip((d - 0.94) / 0.06, 0, 1)[..., None]
    return rgb * (1 - edge) + TIRE * edge


def rim_photo(name, cx, cy, r, tint=None, cap=None):
    """A rim cropped from a photo (centre/radius of the rim's outer flange in pixels). The white studio background
    seen through the openings becomes a dark drum. tint: grey the picture and colour it (painted steel); cap: a chrome
    dog-dish cap of that radius (0..1) over the centre."""
    im = Image.open(ref(name)).convert("RGB")
    im = im.crop((round(cx - r), round(cy - r), round(cx + r), round(cy + r))).resize((RIM_PX * 4,) * 2, Image.LANCZOS)
    a = np.asarray(im).astype(np.float32) / 255
    bg = (a.min(2) > 0.94) & ((a.max(2) - a.min(2)) < 0.035)
    bg = np.asarray(Image.fromarray((bg * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(3))) > 127
    if tint is not None:
        g = a.mean(2, keepdims=True)
        g = g / max(np.percentile(g, 80), 1e-3)
        a = np.clip(g * np.array(tint), 0, 1)
    a[bg] = HOLE
    if cap is not None:
        n = a.shape[0]
        yy, xx = np.mgrid[0:n, 0:n]
        d = np.hypot(xx - (n - 1) / 2, yy - (n - 1) / 2) / (n / 2)
        shade = 0.55 + 0.4 * (1 - d / cap) + 0.15 * ((yy - xx) / n)  # domed: bright centre, darker rim
        chrome = np.clip(shade, 0, 1)[..., None] * np.array([0.86, 0.87, 0.9])
        ring = (d > cap - 0.04) & (d < cap)
        m = d < cap
        a[m] = chrome[m]
        a[ring] = 0.35
    a = np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).resize((RIM_PX,) * 2, Image.LANCZOS))
    return _disc(a.astype(np.float32) / 255)


def whitewall(pic, inner=0.74, white=(0.9, 0.89, 0.85)):
    """The rim picture shrunk to `inner` of the disc inside a whitewall band (a disc that reaches the tyre, so the
    mesh needs no separate whitewall ring)."""
    n = pic.shape[0]
    big = n * 4
    yy, xx = np.mgrid[0:big, 0:big]
    d = np.hypot(xx - (big - 1) / 2, yy - (big - 1) / 2) / (big / 2)
    out = np.zeros((big, big, 3), np.float32) + np.array(white, np.float32) * (0.92 + 0.08 * (1 - d))[..., None]
    k = round(big * inner)
    small = np.asarray(Image.fromarray((np.clip(pic, 0, 1) * 255).astype(np.uint8)).resize((k, k), Image.LANCZOS)).astype(np.float32) / 255
    o = (big - k) // 2
    sm = d[o:o + k, o:o + k] < inner * 0.985
    region = out[o:o + k, o:o + k]
    region[sm] = small[sm]
    a = np.asarray(Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).resize((n, n), Image.LANCZOS))
    return _disc(a.astype(np.float32) / 255)


def rim_military(paint, rust=False):
    """Two-piece military rim after hmmwv_wheel_scheme.png: flat disc, beadlock ring of 16 bolts near the flange,
    8-bolt hub circle, small centre cap; shaded flat. rust: rust_metal.jpg mottling over the paint."""
    n = RIM_PX * 4
    img = Image.new("RGB", (n, n), (0, 0, 0))
    d = ImageDraw.Draw(img)
    c = (n - 1) / 2
    def circ(rr, fill, outline=None, w=1):
        d.ellipse((c - rr, c - rr, c + rr, c + rr), fill=fill, outline=outline, width=w)
    P = tuple(int(v * 255) for v in paint)
    dark = tuple(int(v * 0.55) for v in P)
    light = tuple(min(255, int(v * 1.2)) for v in P)
    circ(n * 0.5, dark)
    circ(n * 0.47, P)
    circ(n * 0.36, dark)
    circ(n * 0.345, P)
    for i in range(16):  # beadlock bolts
        t = 2 * np.pi * i / 16
        x, y = c + np.cos(t) * n * 0.41, c + np.sin(t) * n * 0.41
        d.ellipse((x - n * 0.018, y - n * 0.018, x + n * 0.018, y + n * 0.018), fill=light, outline=dark)
    circ(n * 0.2, light, dark, 3)
    for i in range(8):  # wheel nuts
        t = 2 * np.pi * i / 8 + np.pi / 8
        x, y = c + np.cos(t) * n * 0.14, c + np.sin(t) * n * 0.14
        d.ellipse((x - n * 0.022, y - n * 0.022, x + n * 0.022, y + n * 0.022), fill=dark)
    circ(n * 0.07, dark)
    circ(n * 0.05, light)
    a = np.asarray(img).astype(np.float32) / 255
    if rust:
        r = Image.open(ref("rust_metal.jpg")).convert("RGB").crop((300, 100, 800, 600)).resize((n, n))
        r = np.asarray(r).astype(np.float32) / 255
        noise = np.asarray(Image.effect_noise((n // 16, n // 16), 60).resize((n, n), Image.BICUBIC)).astype(np.float32) / 255
        k = np.clip((noise - 0.35) * 2.2, 0, 1)[..., None]
        a = a * (1 - k) + r * k * (a.mean(2, keepdims=True) / max(a.mean(), 1e-3)) * 0.9
    a = np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).resize((RIM_PX,) * 2, Image.LANCZOS))
    return _disc(a.astype(np.float32) / 255)


# Rim library: name, metallic, smoothness, picture. A variant picks one (VehicleBuilder.Variant rim:), the builder
# copies it into the "rim" atlas item of that variant's palette.
RIMS = [
    ("steel", 0.6, 0.5, lambda: rim_photo("wheel1.jpg", 230.5, 224.5, 191.5)),
    ("steel_white", 0.1, 0.45, lambda: rim_photo("wheel1.jpg", 230.5, 224.5, 191.5, tint=(0.9, 0.9, 0.87))),
    ("steel_dark", 0.3, 0.35, lambda: rim_photo("wheel1.jpg", 230.5, 224.5, 191.5, tint=(0.32, 0.33, 0.34))),
    ("dogdish", 0.3, 0.5, lambda: rim_photo("wheel1.jpg", 230.5, 224.5, 191.5, tint=(0.9, 0.89, 0.85), cap=0.55)),
    ("dogdish_ww", 0.3, 0.5, lambda: whitewall(rim_photo("wheel1.jpg", 230.5, 224.5, 191.5, tint=(0.9, 0.89, 0.85), cap=0.55))),
    ("alloy", 0.7, 0.6, lambda: rim_photo("wheel2.jpg", 279.5, 276.5, 226.5)),
    ("rust_spoke", 0.0, 0.15, lambda: rim_photo("wheel3.jpg", 273.5, 276, 249 * 0.8)),
    ("rust_steel", 0.0, 0.15, lambda: rim_photo("wheel4.jpg", 274.5, 277.5, 246 * 0.8)),
    ("military_olive", 0.05, 0.25, lambda: rim_military((0.27, 0.29, 0.21))),
    ("military_tan", 0.05, 0.25, lambda: rim_military((0.55, 0.49, 0.37))),
    ("military_rust", 0.0, 0.12, lambda: rim_military((0.5, 0.45, 0.36), rust=True)),
]


def round_lamp(L, cx, cy, r, bezel=CHROME, lens=LENS):
    L.circle(cx, cy, r, bezel)
    L.circle(cx, cy, r * 0.8, LENS_EDGE)
    L.circle(cx, cy, r * 0.72, lens)
    L.circle(cx, cy, r * 0.3, REFLECT)
    L.circle(cx, cy, r * 0.12, lens)


def rect_lamp(L, box, lens=LENS, ribs=3):
    x0, y0, x1, y1 = box
    L.rect(box, LENS_EDGE, 0.08)
    L.rect((x0 + 0.04 * (x1 - x0), y0 + 0.12 * (y1 - y0), x1 - 0.04 * (x1 - x0), y1 - 0.12 * (y1 - y0)), lens, 0.06)
    for i in range(1, ribs + 1):  # prism ribs
        x = x0 + (x1 - x0) * i / (ribs + 1)
        L.rect((x - 0.004, y0 + 0.15 * (y1 - y0), x + 0.004, y1 - 0.15 * (y1 - y0)), REFLECT)


# ------------------------------------------------------------------ items: (id, width m, height m, draw) or px size

def front_c10(L):
    L.rect((0, 0, 1, 1), CHROME, 0.08)
    L.rect((0.014, 0.07, 0.986, 0.93), BLACK, 0.05)
    for side in (0, 1):  # quad stacked rectangular headlights in chrome bezels
        x0 = 0.03 if side == 0 else 0.81
        L.rect((x0, 0.12, x0 + 0.16, 0.88), CHROME_DK, 0.06)
        rect_lamp(L, (x0 + 0.01, 0.17, x0 + 0.15, 0.48))
        rect_lamp(L, (x0 + 0.01, 0.53, x0 + 0.15, 0.84))
    # egg-crate grille: dark cells in a chrome grid, heavier middle bar
    gx0, gx1, gy0, gy1 = 0.21, 0.79, 0.14, 0.86
    L.rect((gx0, gy0, gx1, gy1), CHROME_DK)
    cols, rows = 8, 4
    for c in range(cols):
        for r in range(rows):
            cx0 = gx0 + (gx1 - gx0) * c / cols
            cy0 = gy0 + (gy1 - gy0) * r / rows
            L.rect((cx0 + 0.006, cy0 + 0.035, cx0 + (gx1 - gx0) / cols - 0.006, cy0 + (gy1 - gy0) / rows - 0.035), MESH_DK)
    L.rect((gx0 - 0.01, 0.47, gx1 + 0.01, 0.53), CHROME)
    L.rect((0.495, gy0, 0.505, gy1), CHROME)


def front_f100(L):
    L.rect((0, 0, 1, 1), CHROME, 0.1)
    L.rect((0.012, 0.07, 0.988, 0.93), BLACK, 0.08)
    for cx in (0.121, 0.879):  # round headlights in bezels, amber parking lamp below
        round_lamp(L, cx, 0.47, 0.33)
        L.rect((cx - 0.037, 0.82, cx + 0.037, 0.9), AMBER, 0.2)
    L.rect((0.21, 0.13, 0.79, 0.87), MESH_DK, 0.05)
    for y in (0.3, 0.5, 0.7):  # horizontal bar grille
        L.rect((0.2, y - 0.04, 0.8, y + 0.04), CHROME)
    L.rect((0.49, 0.12, 0.51, 0.88), CHROME)
    L.rect((0.46, 0.42, 0.54, 0.58), CHROME_DK, 0.2)  # plain centre boss, no badge


def grille_llv(L):
    L.rect((0, 0, 1, 1), PLASTIC, 0.06)
    L.rect((0.03, 0.08, 0.97, 0.92), MESH_DK, 0.05)
    for i in range(4):
        y = 0.2 + i * 0.2
        L.rect((0.05, y - 0.045, 0.95, y + 0.045), CHROME_DK)


def head_llv(L):
    L.rect((0, 0, 1, 1), PLASTIC, 0.08)
    rect_lamp(L, (0.08, 0.1, 0.92, 0.9), ribs=4)
    L.circle(0.5, 0.5, 0.18, REFLECT)


def grille_icecream(L):
    L.rect((0, 0, 1, 1), CHROME, 0.04)
    L.rect((0.03, 0.05, 0.97, 0.95), MESH_DK)
    for i in range(6):
        y = 0.14 + i * 0.145
        L.rect((0.04, y - 0.03, 0.96, y + 0.03), CHROME_DK)


def head_round_sq(L):
    L.rect((0, 0, 1, 1), CHROME, 0.12)
    L.rect((0.06, 0.06, 0.94, 0.94), PLASTIC, 0.1)
    round_lamp(L, 0.5, 0.5, 0.4)


def head_round(L):
    L.rect((0, 0, 1, 1), BLACK, 0.1)
    round_lamp(L, 0.5, 0.5, 0.42, bezel=PLASTIC)


def grille_humvee(L):
    L.rect((0, 0, 1, 1), OLIVE_DK, 0.05)
    n = 7
    for i in range(n):
        cx = (i + 0.5) / n
        L.rect((cx - 0.028, 0.08, cx + 0.028, 0.92), MESH_DK, 0.3)


def head_e80(L):  # '80s sedan: wide rectangular headlight, clear ribbed lens in a dark frame, side marker outboard
    L.rect((0, 0, 1, 1), PLASTIC, 0.04)
    rect_lamp(L, (0.03, 0.12, 0.8, 0.88), ribs=6)
    L.rect((0.83, 0.12, 0.97, 0.88), AMBER, 0.08)


def grille_e80(L):  # full-height dark grille between the headlights: thin chrome frame, horizontal slats
    L.rect((0, 0, 1, 1), CHROME_DK, 0.04)
    L.rect((0.008, 0.08, 0.992, 0.92), MESH_DK, 0.03)
    for i in range(1, 6):
        y = 0.08 + 0.84 * i / 6
        L.rect((0.012, y - 0.02, 0.988, y + 0.02), PLASTIC)
    L.rect((0.47, 0.3, 0.53, 0.7), CHROME, 0.3)   # small badge, no brand


def tail_e80(L):  # wide tail lamp: red over a lower row of amber (outboard) + white reverse (inboard)
    L.rect((0, 0, 1, 1), PLASTIC, 0.04)
    L.rect((0.02, 0.06, 0.98, 0.6), RED, 0.04)
    for i in range(1, 8):
        x = i / 8
        L.rect((x - 0.004, 0.1, x + 0.004, 0.56), RED_DK)
    L.rect((0.02, 0.64, 0.4, 0.94), REVERSE, 0.04)
    L.rect((0.42, 0.64, 0.98, 0.94), AMBER, 0.04)


def tail_c10(L):  # tall red lens, white reverse lamp at the bottom
    L.rect((0, 0, 1, 1), CHROME, 0.15)
    L.rect((0.1, 0.03, 0.9, 0.8), RED_DK, 0.1)
    for i in range(4):
        y0 = 0.06 + i * 0.185
        L.rect((0.16, y0, 0.84, y0 + 0.15), RED, 0.15)
    L.rect((0.1, 0.83, 0.9, 0.97), REVERSE, 0.15)


def tail_f100(L):
    L.rect((0, 0, 1, 1), CHROME, 0.25)
    L.rect((0.14, 0.05, 0.86, 0.72), RED, 0.25)
    L.rect((0.3, 0.14, 0.7, 0.6), RED_DK, 0.3)
    L.rect((0.14, 0.76, 0.86, 0.95), REVERSE, 0.25)


def tail_llv(L):  # three round lamps on a black backplate: red, red, amber
    L.rect((0, 0, 1, 1), BLACK, 0.2)
    for i, lens in enumerate((RED, RED, AMBER)):
        cy = (i + 0.5) / 3
        L.circle(0.5, cy, 0.14, CHROME_DK)
        L.circle(0.5, cy, 0.11, lens)
        L.circle(0.5, cy, 0.04, LENS_EDGE if lens is AMBER else RED_DK)


def tail_rect(L):
    L.rect((0, 0, 1, 1), CHROME, 0.15)
    L.rect((0.1, 0.06, 0.9, 0.66), RED, 0.12)
    L.rect((0.1, 0.7, 0.9, 0.94), AMBER, 0.12)


def tail_humvee(L):
    L.rect((0, 0, 1, 1), BLACK, 0.1)
    L.rect((0.1, 0.08, 0.9, 0.5), RED, 0.1)
    L.rect((0.1, 0.56, 0.9, 0.92), AMBER, 0.1)


def amber_rect(L):
    L.rect((0, 0, 1, 1), CHROME_DK, 0.2)
    L.rect((0.06, 0.15, 0.94, 0.85), AMBER, 0.2)
    for i in range(1, 5):
        L.rect((i / 5 - 0.008, 0.2, i / 5 + 0.008, 0.8), ((196, 108, 14), 0.0, 0.8, (210, 105, 16)))


def marker(lens):
    def draw(L):
        L.rect((0, 0, 1, 1), CHROME_DK, 0.3)
        L.rect((0.08, 0.18, 0.92, 0.82), lens, 0.3)
    return draw


def plate(txt, band=PLATE_INK):
    def draw(L):  # generic plate: no state name, a coloured band, dark characters, bolt holes
        L.rect((0, 0, 1, 1), PLATE_INK, 0.06)
        L.rect((0.02, 0.04, 0.98, 0.96), PLATE, 0.05)
        L.rect((0.06, 0.1, 0.94, 0.2), band, 0.3)
        L.text(0.5, 0.62, txt, 0.4, PLATE_INK)
        for x in (0.18, 0.82):
            L.circle(x, 0.15, 0.035, CHROME_DK)
    return draw


def windshield(L):
    """Dusty dark grey windscreen after Assets/REFs/Vehicles/wipers.png (without its snow): matt dust with two wiped sectors
    (tandem wipers, faint arc streaks) and the blades parked at the bottom."""
    rng = np.random.default_rng(11)
    w, h = L.w, L.h

    def soft(cols, rows):  # smooth noise 0..1
        n = Image.fromarray(rng.integers(0, 256, (rows, cols), dtype=np.uint8).astype(np.uint8))
        return np.asarray(n.resize((w, h), Image.BICUBIC), np.float32) / 255

    def step(lo, hi, v):
        t = np.clip((v - lo) / (hi - lo), 0, 1)
        return t * t * (3 - 2 * t)

    X, Y = np.meshgrid((np.arange(w) + 0.5) / h, 1 - (np.arange(h) + 0.5) / h)  # units of the height, y up
    aspect = w / h
    edge = np.minimum(np.minimum(X, aspect - X), np.minimum(Y, 1 - Y))
    dust = 0.72 + 0.22 * (soft(9, 5) - 0.5) + 0.16 * (soft(40, 18) - 0.5) + 0.08 * (soft(110, 48) - 0.5)
    dust += 0.22 * (1 - step(0, 0.16, edge)) + 0.10 * (1 - Y)   # gathers in the corners and along the bottom
    clean = np.zeros_like(X)
    for px in (0.17 * aspect, 0.575 * aspect):
        dx, dy = X - px, Y - 0.06
        r, a = np.hypot(dx, dy), np.degrees(np.arctan2(dy, dx))
        sector = step(0.19, 0.22, r) * (1 - step(0.83, 0.86, r)) * step(1, 4, a) * (1 - step(96, 101, a))
        radii = np.linspace(0, 1, 34)
        ring = np.interp(r, radii, np.convolve(rng.random(34), [0.25, 0.5, 0.25], "same"))
        fine = np.interp(r, np.linspace(0, 1, 90), rng.random(90))
        streak = (0.62 * step(0.42, 0.72, ring) + 0.12 * fine) * step(88, 12, a)  # thicker where the blade stops
        rim = 0.30 * step(0.79, 0.84, r)                                          # dust pushed to the outer edge
        clean = np.maximum(clean, sector * np.clip(0.96 - streak - rim, 0, 1))
    k = np.clip(dust * (1 - clean) + 0.05 * clean, 0, 1)[..., None]
    col = np.array([34, 36, 39]) * (1 - k) + np.array([96, 96, 95]) * k
    smooth = 0.82 * (1 - k[..., 0]) + 0.28 * k[..., 0]
    ms = np.zeros((h, w, 4), np.uint8)
    ms[..., 3] = (smooth * 255).astype(np.uint8)
    L.a.paste(Image.fromarray(col.astype(np.uint8), "RGB"))
    L.m.paste(Image.fromarray(ms, "RGBA"))
    for px in (0.17, 0.575):   # blade just above the cowl + its arm from the pivot
        L.polygon([(px + 0.085, 0.925), (px + 0.375, 0.915), (px + 0.375, 0.94), (px + 0.085, 0.95)], BLACK)
        L.polygon([(px - 0.01, 1.0), (px + 0.015, 1.0), (px + 0.235, 0.93), (px + 0.22, 0.915)], BLACK)


ITEMS = [
    ("front_c10", 1.86, 0.40, front_c10),
    ("front_f100", 1.90, 0.39, front_f100),
    ("grille_icecream", 0.80, 0.42, grille_icecream),
    ("grille_llv", 0.80, 0.32, grille_llv),
    ("grille_e80", 0.74, 0.105, grille_e80),
    ("grille_humvee", 0.62, 0.24, grille_humvee),
    ("head_llv", 0.30, 0.23, head_llv),
    ("head_e80", 0.33, 0.11, head_e80),
    ("tail_e80", 0.30, 0.18, tail_e80),
    ("head_round_sq", 0.26, 0.26, head_round_sq),
    ("head_round", 0.22, 0.22, head_round),
    ("amber_rect", 0.16, 0.07, amber_rect),
    ("tail_humvee", 0.14, 0.18, tail_humvee),
    ("tail_c10", 0.13, 0.42, tail_c10),
    ("tail_llv", 0.13, 0.42, tail_llv),
    ("tail_rect", 0.12, 0.20, tail_rect),
    ("tail_f100", 0.10, 0.24, tail_f100),
    ("marker_amber", 0.12, 0.05, marker(AMBER)),
    ("marker_red", 0.12, 0.05, marker(RED)),
    # Rust (laid over the variant's Paint by the builder; see the module doc). Edges: bottom at v = 0 of the quad.
    # Pixel sizes (≈ 150 px/m for a 1 m strip, coarser than the lamps: rust reads as texture, not detail).
    ("rust_edge_a", (192, 48), None, rust_edge(0.38, 0.22, 0.8, 3)),   # rusty rim along the bottom
    ("rust_edge_b", (192, 64), None, rust_edge(0.6, 0.32, 0.95, 7)),   # rotten bottom, rust well up the panel
    ("rust_spot_a", (60, 76), None, rust_spot((0.69, 0.02, 1.0, 0.41))),
    ("rust_spot_b", (92, 70), None, rust_spot((0.07, 0.1, 0.71, 0.6))),
    ("rust_spot_c", (72, 60), None, rust_spot((0.06, 0.58, 0.56, 1.0))),
    ("rim", (RIM_PX, RIM_PX), None, None),   # repainted per variant from the rim library
    ("windshield", (224, 96), None, windshield),   # put on by VehicleMesh.GlassPane
    ("plate_a", (128, 64), None, plate("4KX 217")),
    ("plate_b", (128, 64), None, plate("8MPL 03", PLATE_RED)),
    ("plate_c", (128, 64), None, plate("BR1 559")),
]


def pack(items):
    """Shelf packer over two free regions (the palette block bottom-left is reserved). Returns id -> (x, y, w, h)."""
    regions = [[0, 0, SIZE, SIZE - PALETTE], [PALETTE, SIZE - PALETTE, SIZE, SIZE]]  # x0, y0, x1, y1 (y down)
    shelves = []  # [region, y, height, x]
    out = {}
    for name, w, h in sorted(items, key=lambda t: -t[2]):
        fw, fh = w + PAD * 2, h + PAD * 2
        placed = False
        for s in shelves:
            reg = regions[s[0]]
            if fh <= s[2] and s[3] + fw <= reg[2]:
                out[name] = (s[3] + PAD, s[1] + PAD, w, h)
                s[3] += fw
                placed = True
                break
        if placed:
            continue
        for ri, reg in enumerate(regions):
            top = max([s[1] + s[2] for s in shelves if s[0] == ri], default=reg[1])
            if top + fh <= reg[3] and reg[0] + fw <= reg[2]:
                shelves.append([ri, top, fh, reg[0] + fw])
                out[name] = (reg[0] + PAD, top + PAD, w, h)
                placed = True
                break
        if not placed:
            raise SystemExit(f"atlas full at {name} ({w}x{h}): lower DENSITY or raise SIZE")
    return out


def pad_edges(img, x, y, w, h):
    """Replicates the item's border pixels PAD px outward."""
    tile = img.crop((x, y, x + w, y + h))
    for d in range(1, PAD + 1):
        img.paste(tile.crop((0, 0, w, 1)), (x, y - d))
        img.paste(tile.crop((0, h - 1, w, h)), (x, y + h - 1 + d))
    col_l = img.crop((x, y - PAD, x + 1, y + h + PAD))
    col_r = img.crop((x + w - 1, y - PAD, x + w, y + h + PAD))
    for d in range(1, PAD + 1):
        img.paste(col_l, (x - d, y - PAD))
        img.paste(col_r, (x + w - 1 + d, y - PAD))


def main():
    sizes = []
    for name, w, h, _ in ITEMS:
        if isinstance(w, tuple):
            sizes.append((name, w[0], w[1]))
        else:
            sizes.append((name, max(16, round(w * DENSITY)), max(12, round(h * DENSITY))))
    rects = pack(sizes)
    albedo = Image.new("RGB", (SIZE, SIZE), (90, 90, 90))
    ms = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 80))
    emis = Image.new("RGB", (SIZE, SIZE), (0, 0, 0))
    rust = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    rims = Image.new("RGB", (RIM_PX * len(RIMS), RIM_PX))
    rim_pics = {}
    for i, (rname, _, _, make) in enumerate(RIMS):
        pic = Image.fromarray((np.clip(make(), 0, 1) * 255).astype(np.uint8), "RGB")
        rim_pics[rname] = pic
        rims.paste(pic, (i * RIM_PX, 0))
    for name, _, _, draw in ITEMS:
        x, y, w, h = rects[name]
        if name == "rim":
            albedo.paste(rim_pics["steel"], (x, y))
            pad_edges(albedo, x, y, w, h)
            ms.paste((int(0.6 * 255), 0, 0, int(0.5 * 255)), (x - PAD, y - PAD, x + w + PAD, y + h + PAD))
            continue
        if name.startswith("rust_"):
            p = draw(w, h)
            item = Image.fromarray((np.clip(p, 0, 1) * 255).astype(np.uint8), "RGBA")
            rust.paste(item, (x, y))
            pad_edges(rust, x, y, w, h)
            preview = Image.new("RGB", (w, h), (128, 128, 128))   # the builder repaints it per variant
            preview.paste(item, (0, 0), item)
            albedo.paste(preview, (x, y))
            pad_edges(albedo, x, y, w, h)
            ms.paste((0, 0, 0, int(0.12 * 255)), (x - PAD, y - PAD, x + w + PAD, y + h + PAD))
            continue
        L = Layers(w, h)
        draw(L)
        a, m, e = L.done(w, h)
        for img, part in ((albedo, a), (ms, m), (emis, e)):
            img.paste(part, (x, y))
            pad_edges(img, x, y, w, h)
    # Mark the reserved palette block (overwritten by the builder).
    pal = Image.new("RGB", (PALETTE, PALETTE), (255, 0, 255))
    albedo.paste(pal, (0, SIZE - PALETTE))
    os.makedirs(OUT, exist_ok=True)
    albedo.save(os.path.join(OUT, "VehicleDetails_Albedo.png"))
    ms.save(os.path.join(OUT, "VehicleDetails_MS.png"))
    emis.save(os.path.join(OUT, "VehicleDetails_Emission.png"))
    rust.save(os.path.join(OUT, "VehicleDetails_Rust.png"))
    rims.save(os.path.join(OUT, "VehicleDetails_Rims.png"))
    with open(os.path.join(OUT, "VehicleDetails_Rims.txt"), "w", encoding="utf-8") as f:
        f.write(f"# Rim library: VehicleDetails_Rims.png, {RIM_PX}px pictures left to right: name metallic smoothness. "
                f"Generated by ArtSource/make_vehicle_details.py.\n")
        for rname, met, sm, _ in RIMS:
            f.write(f"{rname} {met} {sm}\n")
    with open(os.path.join(OUT, "VehicleDetails_Layout.txt"), "w", encoding="utf-8") as f:
        f.write(f"# Vehicle detail atlas {SIZE}x{SIZE}: id x y w h (pixels, top-left origin). Palette block: bottom-left "
                f"{PALETTE}x{PALETTE}. Generated by ArtSource/make_vehicle_details.py.\n")
        for name, _, _, _ in ITEMS:
            f.write("{} {} {} {} {}\n".format(name, *rects[name]))
    print(f"{len(ITEMS)} items -> {os.path.abspath(OUT)}")


if __name__ == "__main__":
    main()
