"""Seamless level textures from the photo refs in Assets/REFs → Assets/Textures (512², JPG).

Run from the repo root:  py -I ArtSource/make_level_textures.py
Each texture: crop (tile textures: grid-aligned to the grout lines, whole number of tiles), flatten the low-frequency
lighting, then make it wrap: blend the centre of the crop with a copy rolled by half its size (edges come from the
rolled copy, whose borders are the crop's continuous middle). For tile textures the roll is a whole number of tiles,
so the grout grid stays crisp through the blend. Greyscale ones are tinted per material (LevelTextures.TintFor).
"""
import os
import numpy as np
from PIL import Image, ImageFilter

REFS = "Assets/REFs"


def ref(name):
    """Path of a reference picture by file name, whichever topic folder of Assets/REFs it lies in."""
    for folder, _, files in os.walk(REFS):
        if name in files:
            return os.path.join(folder, name)
    raise FileNotFoundError(f"{name} not found under {REFS}")

OUT = "Assets/Textures"
SIZE = 512


def load(name):
    return np.asarray(Image.open(ref(name)).convert("RGB"), dtype=np.float32) / 255.0


def lum(a):
    return a[..., 0] * 0.299 + a[..., 1] * 0.587 + a[..., 2] * 0.114


def blur_wrap(a, radius):
    """Gaussian blur with wrap-around (FFT, so it is periodic by construction)."""
    h, w = a.shape[:2]
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.fftfreq(w)[None, :]
    kernel = np.exp(-2 * (np.pi * radius) ** 2 * (fx * fx + fy * fy))
    if a.ndim == 2:
        return np.real(np.fft.ifft2(np.fft.fft2(a) * kernel))
    return np.stack([np.real(np.fft.ifft2(np.fft.fft2(a[..., c]) * kernel)) for c in range(a.shape[2])], -1)


def flatten(a, radius, keep=0.25):
    """Removes most of the low-frequency light falloff (keeps `keep` of it so the surface isn't dead flat)."""
    low = blur_wrap(a, radius)
    mean = a.reshape(-1, a.shape[-1]).mean(0)
    return np.clip(a - low * (1 - keep) + mean * (1 - keep), 0, 1)


def make_seamless(a):
    """Wraps on both axes: X first, then Y. Each pass blends the image with a copy rolled by half along that axis
    only, taking the rolled copy near the two borders; the rolled copy's own seam sits in the middle, where the
    original is used — so no seam cross is left behind."""
    for axis in (1, 0):
        n = a.shape[axis]
        rolled = np.roll(a, n // 2, axis=axis)
        d = np.abs(np.linspace(-1, 1, n))
        m = np.clip((d - 0.45) / 0.5, 0, 1)
        m = m * m * (3 - 2 * m)
        m = m[None, :, None] if axis == 1 else m[:, None, None]
        a = a * (1 - m) + rolled * m
    return a


def grout_lines(profile, pitch_guess):
    """Positions of the dark grout minima along a 1D luminance profile (one per pitch)."""
    p = np.convolve(profile, np.ones(3) / 3, mode="same")
    lines, i = [], 0
    n = len(p)
    # first minimum within the first pitch
    start = int(np.argmin(p[: int(pitch_guess)]))
    lines.append(start)
    while True:
        c = lines[-1] + pitch_guess
        lo, hi = int(c - pitch_guess * 0.2), int(c + pitch_guess * 0.2)
        if hi >= n:
            break
        lines.append(lo + int(np.argmin(p[lo:hi])))
    return lines


def save(a, name, grey, size=SIZE):
    img = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
    img = img.resize((size, size), Image.LANCZOS)
    if grey:
        img = img.convert("L")
    path = os.path.join(OUT, name)
    img.save(path, quality=90, optimize=True)
    g = np.asarray(img.convert("L"), dtype=np.float32) / 255.0
    print(f"{path}: mean {g.mean():.3f}")


def concrete():
    a = load("NEW_Floor_Texture.jpg")            # 540×360 smooth concrete
    h, w = a.shape[:2]
    a = a[:, (w - h) // 2:(w - h) // 2 + h]
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 40)
    save(make_seamless(a), "Concrete.jpg", grey=True)


def asphalt():
    a = load("asphalt.jpg")                      # 639×480 fine aggregate
    h, w = a.shape[:2]
    a = a[:, (w - h) // 2:(w - h) // 2 + h]
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 40, keep=0.15)
    # A touch more contrast: the game asphalt is dark, the photo is washed out.
    m = a.mean()
    a = np.clip(m + (a - m) * 1.35, 0, 1)
    save(make_seamless(a), "Asphalt.jpg", grey=True)


def cells(src, pitch, inset):
    """All tile cells of the photo (between detected grout lines, inset past the grout) as float arrays."""
    a = load(src)
    L = lum(a)
    xs = grout_lines(L.mean(0), pitch)
    ys = grout_lines(L.mean(1), pitch)
    out = []
    for r in range(len(ys) - 1):
        for c in range(len(xs) - 1):
            y0, y1, x0, x1 = ys[r] + inset, ys[r + 1] - inset, xs[c] + inset, xs[c + 1] - inset
            if y1 - y0 > pitch * 0.6 and x1 - x0 > pitch * 0.6:
                out.append(a[y0:y1, x0:x1])
    # Drop cells with a grout line running through them (the photo's tile pitch drifts, so some detected cells
    # straddle a joint): a full-length dark row or column well below the cell's own mean.
    def straddles(c):
        l = lum(c)
        k = max(2, l.shape[0] // 10)
        inner = l[k:-k, k:-k]
        return min(inner.mean(0).min(), inner.mean(1).min()) < l.mean() - 0.06
    clean = [c for c in out if not straddles(c)]
    out = clean if len(clean) >= 16 else out
    # Grout colour: the darkest decile along the detected lines.
    g = np.concatenate([a[:, x].reshape(-1, 3) for x in xs] + [a[y, :].reshape(-1, 3) for y in ys])
    gl = lum(g)
    grout = g[gl <= np.quantile(gl, 0.25)].mean(0)
    print(f"{src}: {len(out)} cells, grout {np.round(grout, 2)}")
    return out, grout


def tile_sheet(picks, n, grout, grout_px, even=0.5, seed=1):
    """n×n regular grid: each cell = a photo cell resized into the interior, grout lines on the cell borders
    (half on each texture edge, so the sheet wraps by construction). `even` pulls each cell's mean toward the
    common mean (less patchy)."""
    rng = np.random.default_rng(seed)
    cell = SIZE // n
    inner = cell - grout_px
    sheet = np.tile(grout, (SIZE, SIZE, 1)).astype(np.float32)
    means = np.array([p.reshape(-1, 3).mean(0) for p in picks])
    common = means.mean(0)
    for r in range(n):
        for c in range(n):
            k = (r * n + c) % len(picks)
            src = picks[k]
            img = Image.fromarray((np.clip(src, 0, 1) * 255).astype(np.uint8)).resize((inner, inner), Image.LANCZOS)
            t = rng.integers(4)
            if t:
                img = img.transpose([Image.ROTATE_90, Image.ROTATE_180, Image.FLIP_LEFT_RIGHT][t - 1])
            v = np.asarray(img, dtype=np.float32) / 255.0
            v = v + (common - means[k]) * even
            y = r * cell + grout_px // 2
            x = c * cell + grout_px // 2
            sheet[y:y + inner, x:x + inner] = v
    # Soften the grout edges a little (periodic blur keeps the wrap).
    soft = blur_wrap(sheet, 0.7)
    return np.clip(soft, 0, 1)


def tile_white():
    cs, grout = cells("old-white-tile-wall.jpg", 85.7, 7)
    rng = np.random.default_rng(7)
    picks = [np.repeat(lum(c)[..., None], 3, -1) for c in cs]
    order = rng.permutation(len(picks))
    picks = [picks[i] for i in order]
    grout = np.repeat(lum(grout[None])[0], 3) * 0.8
    picks = [0.55 + (c - 0.55) * 0.8 for c in picks]           # lower in-cell contrast
    grout = np.full(3, 0.58, np.float32)                       # light grey grout: reads at a distance, not a grid
    a = tile_sheet(picks, 8, grout, 4, even=0.8)
    save(a, "Tile_White.jpg", grey=True)


def tile_broken():
    cs, grout = cells("tile_wall_broken.jpg", 49.0, 4)
    # Score: intact glazed tiles are yellow and even; broken ones (brick / plaster showing) are brown-grey and busy.
    def yellow(c):
        m = c.reshape(-1, 3).mean(0)
        return (m[0] + m[1]) * 0.5 - m[2]
    lit = [c for c in cs if lum(c).mean() > 0.35]                 # drop the dark, weedy bottom row
    scored = sorted(lit, key=yellow, reverse=True)
    k = max(1, len(scored) // 3)
    intact, broken = scored[:k], scored[-k:]
    rng = np.random.default_rng(11)
    n = 8
    picks = []
    for i in range(n * n):
        pool = broken if rng.random() < 0.28 else intact
        picks.append(pool[rng.integers(len(pool))])
    # Calm the photo down for a floor: a bit desaturated and lower contrast.
    out = []
    for c in picks:
        g = lum(c)[..., None]
        c = g + (c - g) * 0.75
        m = c.mean()
        out.append(m + (c - m) * 0.75)
    a = tile_sheet(out, n, grout * 0.6 + 0.2, 3, even=0.5, seed=5)
    save(a, "Tile_Broken.jpg", grey=False)


def painted_wood():
    """Old white-painted boards (suburb trims / picket fences): greyscale, grain running along V, 256 — tinted
    per material, so it stays light."""
    a = load("white-painted-old-wood-pbr-texture.jpg")   # 800×800, grain vertical
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 60, keep=0.1)
    # Lift toward white keeping the dark grain/cracks (mean ≈ 0.88): the tint can't exceed 1, so a darker texture
    # would turn a white material grey.
    a = 1 - (1 - a) * (0.12 / (1 - a.mean()))
    save(make_seamless(a), "Wood_PaintedWhite.jpg", grey=True, size=256)


def grass():
    """Lawn grass (all grass materials: suburb lawns, Dinery verges, Baseball field): 256, light on detail. Colour is
    divided by its own mean (≈ neutral grey on average) and the hue spread halved, so the material tint still sets the
    green while the texture keeps a hint of dry/yellow vs lush patches. Contrast is damped: from the top-down camera
    a sharp blade pattern turns into noise."""
    a = load("grass.jpg")                        # 554×554, already roughly tileable
    a = flatten(a, 40, keep=0.12)   # low-frequency blotches would repeat visibly every tile
    mean = a.reshape(-1, 3).mean(0)
    L = lum(a)[..., None]
    chroma = a / mean - lum(a / mean)[..., None]  # per-pixel hue offset from the average green
    a = L / L.mean() * 0.8 + chroma * 0.5 * 0.8
    m = a.mean()
    a = np.clip(m + (a - m) * 0.8, 0, 1)
    a = make_seamless(a)
    # Downsample in two steps with a slight blur: the 256 texture should hold patches, not single blades.
    img = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))
    save(np.asarray(img, dtype=np.float32) / 255.0, "Grass.jpg", grey=False, size=256)


# ---------------------------------------------------------------- town (Main Street level) + props

ART = "ArtSource/Textures"


def load_art(name):
    return np.asarray(Image.open(os.path.join(ART, name)).convert("RGB"), dtype=np.float32) / 255.0


def hedge():
    """Clipped hedge leaves (ArtSource/Textures/bush.jpg, 554², already near-tileable) for the hedge walls
    (Suburb_Hedge / Suburb_HedgeTop): 256, colour divided by its mean like the grass, so the material tint keeps each
    hedge's green, with the yellow-lit vs shaded leaf hue spread kept at 60 %. Leaf contrast is kept higher than the
    grass (the dark gaps between the leaves give the box its depth) but softened a little for the top-down camera."""
    a = load_art("bush.jpg")
    a = flatten(a, 50, keep=0.15)
    mean = a.reshape(-1, 3).mean(0)
    L = lum(a)[..., None]
    chroma = a / mean - lum(a / mean)[..., None]
    a = L / L.mean() * 0.8 + chroma * 0.6 * 0.8
    m = a.mean()
    a = np.clip(m + (a - m) * 0.9, 0, 1)
    a = make_seamless(a)
    img = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.5))
    save(np.asarray(img, dtype=np.float32) / 255.0, "Hedge.jpg", grey=False, size=256)


def brick_red():
    """Old red brick (ArtSource vintage-red-brick-wall diffuse, already tileable), colour kept, a bit calmer: 512.
    Buildings use world UVs, 2 m per texture."""
    a = load_art("vintage-red-brick-wall_boracity_1k/vintage-red-brick-wall_boracity/diffuse.png")
    a = flatten(a, 120, keep=0.4)
    g = lum(a)[..., None]
    a = g + (a - g) * 0.85
    save(a, "Brick_Red.jpg", grey=False)


def brick_painted():
    """Painted brick (white-bricks, tileable): greyscale, tinted per material (cream, sage green, slate), 256."""
    a = load_art("white-bricks-pbr-texture-seamless.jpg")
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 50, keep=0.2)
    a = 1 - (1 - a) * (0.2 / max(1e-3, 1 - a.mean()))   # light, keeps the mortar lines
    save(a, "Brick_Painted.jpg", grey=True, size=256)


def metal_corrugated():
    """Corrugated sheet (metalwall): greyscale, ribs along V, tinted per material (shutters, garage doors), 256."""
    a = load_art("metalwall.jpg")
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 60, keep=0.1)
    save(make_seamless(a), "Metal_Corrugated.jpg", grey=True, size=256)


def glass_frosted():
    """Rippled glass (glass.jpg) for the shop windows: greyscale, low contrast, 256 (tinted dark per material)."""
    a = load_art("glass.jpg")
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 40, keep=0.1)
    m = a.mean()
    a = np.clip(m + (a - m) * 0.6, 0, 1)
    save(make_seamless(a), "Glass_Frosted.jpg", grey=True, size=256)


def roof_clay():
    """Clay roof tiles (roof2.png, top half: the orange tiles), colour kept, 256."""
    im = Image.open(os.path.join(ART, "roof2.png")).convert("RGB")
    w, h = im.size
    a = np.asarray(im.crop((int(w * 0.03), int(h * 0.02), int(w * 0.97), int(h * 0.47))), dtype=np.float32) / 255.0
    side = min(a.shape[0], a.shape[1])
    a = a[:side, :side]
    a = flatten(a, 40, keep=0.3)
    save(make_seamless(a), "Roof_Clay.jpg", grey=False, size=256)


def dumpster_lid(n=128, seed=5):
    """One black plastic lid, drawn (the photo lids were a perspective trapezoid with grey background at the edges):
    a raised rim, four stiffening ribs running front to back (along V = image rows), a moulded handle at the front edge
    (bottom rows = v 0), worn speckles. Rows = along the lid, columns = across."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    a = np.full((n, n), 0.11, np.float32)
    # Ribs: 4 raised bands across the width, lit on their left flank, shadowed on the right.
    for c in np.linspace(n * 0.2, n * 0.8, 4):
        d = x - c
        a += np.where(np.abs(d) < 4, 0.05, 0)
        a += np.where((d > -5) & (d <= -3), 0.05, 0)
        a -= np.where((d >= 3) & (d < 5), 0.04, 0)
    # Rim: lighter edge band with a dark groove inside it.
    e = np.minimum(np.minimum(x, n - 1 - x), np.minimum(y, n - 1 - y))
    a = np.where(e < 5, 0.17, a)
    a = np.where((e >= 5) & (e < 7), 0.06, a)
    # Handle: a recessed slot near the front edge (bottom rows).
    hx = np.abs(x - n / 2) < n * 0.18
    a = np.where(hx & (y > n - 20) & (y < n - 12), 0.05, a)
    a = np.where(hx & (y >= n - 12) & (y < n - 10), 0.19, a)
    a += rng.normal(0, 0.012, (n, n)).astype(np.float32)
    a += (rng.random((n, n)) > 0.995).astype(np.float32) * 0.12  # scuffs
    a = blur_wrap(a[..., None], 0.6)[..., 0]
    return np.repeat(np.clip(a, 0, 1)[..., None], 3, -1)


def dumpster():
    """Dumpster atlas 512² (DumpsterBuilder UV rects): top half = front panel (Assets/REFs/Props/dumpster.jpg, stickers and
    graffiti), bottom-left = side panel (dumpster3.jpg plain green steel, colour-matched to the front), bottom-right
    top = lid (the photo's ribbed black lids, stretched), bottom-right bottom = dark steel (rims, wheels, pockets)."""
    front_src = Image.open(ref("dumpster.jpg")).convert("RGB")
    front = np.asarray(front_src.crop((54, 182, 395, 336)).resize((512, 256), Image.LANCZOS), dtype=np.float32) / 255.0
    lid = np.concatenate([dumpster_lid()] * 2, axis=1)  # two lids side by side, 128 px each
    side_src = Image.open(ref("dumpster3.jpg")).convert("RGB")
    side = np.asarray(side_src.crop((200, 318, 440, 440)).resize((256, 256), Image.LANCZOS), dtype=np.float32) / 255.0
    # Match the side's average colour to the front's green body (the photos differ in hue/exposure).
    body = front[60:200].reshape(-1, 3)
    body = body[(body[:, 1] > body[:, 0]) & (body[:, 1] > body[:, 2])]
    side = np.clip(side / side.reshape(-1, 3).mean(0) * body.mean(0) * 0.85, 0, 1)
    dark = np.full((128, 256, 3), 0.16, np.float32)
    rng = np.random.default_rng(3)
    dark += rng.normal(0, 0.025, (128, 256, 1)).astype(np.float32)
    dark = blur_wrap(dark, 1.2)
    a = np.zeros((512, 512, 3), np.float32)
    a[:256] = front
    a[256:, :256] = side
    a[256:384, 256:] = lid
    a[384:, 256:] = np.clip(dark, 0, 1)
    img = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
    path = os.path.join(OUT, "Dumpster.jpg")
    img.save(path, quality=92, optimize=True)
    print(path)


# Trash can atlas cells, pixel rects (x0, y0, x1, y1), y down — SuburbLevelsBuilder.TrashCanCells mirrors them.
# One variant per 512-wide half (green at x 0, grey at x 512); the rubber cell sits in the green half's spare column.
TRASH_CELLS = {
    "front": (0, 0, 152, 256),    # +Z face (away from the wheels), 0.58→0.48 m wide, 0.94 m tall: ~256 px/m
    "back": (152, 0, 304, 256),   # −Z face (wheels, axle pockets)
    "side": (304, 0, 480, 256),   # ±X faces
    "lid": (0, 256, 168, 456),    # lid top, image top = front lip (+Z), bottom = hinge (−Z)
    "edge": (176, 256, 496, 280), # lid edges
    "plain": (176, 288, 496, 512),# handle and anything else
}
TRASH_RUBBER = (480, 0, 512, 256)
TRASH_COLOURS = {"green": (0.34, 0.44, 0.28), "grey": (0.40, 0.41, 0.43)}  # green sampled off REFs/Props/trash_car.png
TRASH_NUMBERS = {"green": "214", "grey": "216"}


def trash_cans():
    """Wheelie bin atlas 1024×512, colour (one material for the whole Prop_TrashCans pair, SuburbLevelsBuilder):
    per variant front / back / side / lid / lid edge / plain cells after REFs/Props/trash_car.png — ribbed band under the
    lid, rounded-corner shading, a moulded panel with a painted house number on the front, wheel pockets and an axle
    housing at the back, a lifting ridge on the sides, lid with a raised rim, front lugs and hinge knuckles; grime
    toward the ground. Grain from REFs/Textures/green_plastic_texture.jpg (luminance, high-passed) and scratches from
    REFs/Textures/black_plastic_texture.jpg (its bright lines), so both colours share the same worn plastic."""
    from PIL import ImageDraw, ImageFont
    W, H = 1024, 512
    rng = np.random.default_rng(21)
    grain_src = lum(load("green_plastic_texture.jpg"))
    grain_src = grain_src - blur_wrap(grain_src, 24)
    grain_src = grain_src / (np.abs(grain_src).std() * 3 + 1e-6)          # ~±0.33 at 1σ·3 → scaled below
    scratch_src = lum(load("black_plastic_texture.jpg"))
    lo, hi = np.percentile(scratch_src, [55, 99.5])
    scratch_src = np.clip((scratch_src - lo) / (hi - lo), 0, 1)

    def crop(src, w, h, seed):
        r = np.random.default_rng(seed)
        sh, sw = src.shape
        scale = r.uniform(0.8, 1.2)
        cw, ch = min(sw, int(w * scale * 2)), min(sh, int(h * scale * 2))
        x0, y0 = r.integers(0, sw - cw + 1), r.integers(0, sh - ch + 1)
        img = Image.fromarray(((src[y0:y0 + ch, x0:x0 + cw] * 0.5 + 0.5).clip(0, 1) * 255).astype(np.uint8))
        return np.asarray(img.resize((w, h), Image.LANCZOS), dtype=np.float32) / 255.0 * 2 - 1

    def scratches(w, h, seed):
        r = np.random.default_rng(seed)
        sh, sw = scratch_src.shape
        cw, ch = min(sw, w * 2), min(sh, h * 2)
        x0, y0 = r.integers(0, sw - cw + 1), r.integers(0, sh - ch + 1)
        img = Image.fromarray((scratch_src[y0:y0 + ch, x0:x0 + cw] * 255).astype(np.uint8))
        return np.asarray(img.resize((w, h), Image.LANCZOS), dtype=np.float32) / 255.0

    def plastic(w, h, colour, seed, scratch=0.10):
        g = crop(grain_src, w, h, seed)
        sc = scratches(w, h, seed + 7)
        base = np.ones((h, w, 1), np.float32) * np.array(colour, np.float32)
        base *= (1 + 0.10 * g)[..., None]
        base = base + (1 - base) * (sc * scratch)[..., None]
        return base

    def vgrad(a, top, bottom):
        h = a.shape[0]
        return a * np.linspace(top, bottom, h, dtype=np.float32)[:, None, None]

    def edges_dark(a, frac, k):
        h, w = a.shape[:2]
        x = np.abs(np.linspace(-1, 1, w))
        m = np.clip((x - (1 - frac)) / frac, 0, 1) ** 1.5
        return a * (1 - k * m)[None, :, None]

    def grime(a, frac, seed, amount=0.55):
        h, w = a.shape[:2]
        r = np.random.default_rng(seed)
        n = blur_wrap(r.random((h, w)).astype(np.float32), 3)
        n = (n - n.min()) / (np.ptp(n) + 1e-6)
        y = np.linspace(0, 1, h)[:, None]
        m = np.clip((y - (1 - frac)) / frac, 0, 1) ** 1.3 * (0.55 + 0.45 * n) * amount
        dirt = np.array((0.20, 0.18, 0.15), np.float32)
        return a * (1 - m[..., None]) + dirt * m[..., None]

    def hline(a, y, t, k):  # darken (k > 0) or lighten (k < 0) a horizontal line
        y0, y1 = int(y), int(y + t)
        if k > 0:
            a[y0:y1] *= 1 - k
        else:
            a[y0:y1] += (1 - a[y0:y1]) * -k

    def vline(a, x, y0, y1, t, k):
        x0, x1 = int(x), int(x + t)
        if k > 0:
            a[int(y0):int(y1), x0:x1] *= 1 - k
        else:
            a[int(y0):int(y1), x0:x1] += (1 - a[int(y0):int(y1), x0:x1]) * -k

    def rib_band(a, ribs, band):
        """Band under the lid: a lighter lip, a shadow line under it, short vertical ribs (dark + highlight)."""
        h, w = a.shape[:2]
        b = int(h * band)
        a[:b] *= 1.06
        hline(a, 0, 3, 0.45)              # the lid's shadow
        hline(a, b, 2, 0.35)
        hline(a, b + 2, 1, -0.15)
        for i in range(ribs):
            x = w * (i + 1) / (ribs + 1)
            vline(a, x - 2, b * 0.35, b, 2, 0.26)    # short gussets hanging from the lip, not full-height tiles
            vline(a, x, b * 0.35, b, 1, -0.14)

    def panel(a, x0, y0, x1, y1):
        """Moulded recess: dark top/left inner edge, light bottom/right."""
        a[int(y0):int(y1), int(x0):int(x1)] *= 0.96
        hline_part = lambda y, k: a.__setitem__((slice(int(y), int(y) + 2), slice(int(x0), int(x1))),
                                                a[int(y):int(y) + 2, int(x0):int(x1)] * (1 - k) if k > 0 else
                                                a[int(y):int(y) + 2, int(x0):int(x1)] + (1 - a[int(y):int(y) + 2, int(x0):int(x1)]) * -k)
        hline_part(y0, 0.30)
        hline_part(y1 - 2, -0.14)
        vline(a, x0, y0, y1, 2, 0.25)
        vline(a, x1 - 2, y0, y1, 2, -0.12)

    def paint_text(a, text, cx, cy, height, seed):
        h, w = a.shape[:2]
        mask = Image.new("L", (w, h), 0)
        d = ImageDraw.Draw(mask)
        f = ImageFont.truetype("Assets/Fonts/Neon/Manrope-ExtraBold.ttf", int(height * 1.35))
        box = d.textbbox((0, 0), text, font=f)
        d.text((cx - (box[2] + box[0]) / 2, cy - (box[3] + box[1]) / 2), text, font=f, fill=255)
        m = np.asarray(mask, dtype=np.float32) / 255.0
        r = np.random.default_rng(seed)
        wear = blur_wrap(r.random((h, w)).astype(np.float32), 1.5)
        wear = (wear - wear.min()) / (np.ptp(wear) + 1e-6)
        m *= np.clip((wear - 0.25) * 3, 0, 1) * 0.85      # brush paint, partly worn off
        paint = np.array((0.88, 0.87, 0.82), np.float32)
        return a * (1 - m[..., None]) + paint * m[..., None]

    atlas = np.zeros((H, W, 3), np.float32)
    for vi, (name, colour) in enumerate(TRASH_COLOURS.items()):
        ox = vi * 512
        seed = 100 * (vi + 1)
        for cell, (x0, y0, x1, y1) in TRASH_CELLS.items():
            w, h = x1 - x0, y1 - y0
            scratch = (0.14 if cell == "lid" else 0.10) * (0.6 if name == "grey" else 1.0)  # lines read stronger on grey
            a = plastic(w, h, colour, seed + x0 + y0, scratch=scratch)
            if cell in ("front", "back", "side"):
                a = vgrad(a, 1.04, 0.86)
                a = edges_dark(a, 0.10, 0.22)
                rib_band(a, 3 if cell != "side" else 4, 0.12)
                if cell == "front":
                    panel(a, w * 0.14, h * 0.24, w * 0.86, h * 0.84)
                    a = paint_text(a, TRASH_NUMBERS[name], w * 0.5, h * 0.44, h * 0.11, seed + 3)
                elif cell == "back":
                    for px in (0.0, 0.78):          # wheel pockets in the lower corners
                        a[int(h * 0.80):, int(w * px):int(w * (px + 0.22))] *= 0.45
                    a[int(h * 0.86):int(h * 0.93), :] *= 0.62   # axle housing
                    hline(a, h * 0.86, 2, -0.12)
                else:
                    hline(a, h * 0.36, 3, 0.22)      # lifting ridge
                    hline(a, h * 0.36 + 3, 2, -0.16)
                    panel(a, w * 0.12, h * 0.42, w * 0.88, h * 0.82)
                a = grime(a, 0.30, seed + x0)
            elif cell == "lid":
                a = a * 1.04
                b = int(w * 0.07)
                a[b:-b, b:-b] *= 0.95                # inner panel a touch lower than the raised rim
                hline(a, b, 2, 0.25); vline(a, b, b, h - b, 2, 0.25)
                hline(a, h - b - 2, 2, -0.12); vline(a, w - b - 2, b, h - b, 2, -0.12)
                for lx in (0.08, 0.80):              # front lugs (top) and hinge knuckles (bottom)
                    a[:int(h * 0.05), int(w * lx):int(w * (lx + 0.12))] *= 0.72
                a[int(h * 0.93):, :] *= 0.55
                for kx in (0.06, 0.30, 0.54, 0.78):
                    a[int(h * 0.93):, int(w * kx):int(w * (kx + 0.16))] /= 0.55 * 1.25
                a = np.clip(a, 0, 1)
                a = vgrad(a, 1.0, 0.94)
            elif cell == "edge":
                hline(a, 0, 2, -0.18)
                hline(a, h - 3, 3, 0.45)
            atlas[y0:y1, ox + x0:ox + x1] = a
    x0, y0, x1, y1 = TRASH_RUBBER
    rub = np.full((y1 - y0, x1 - x0, 3), 0.075, np.float32) + rng.normal(0, 0.012, (y1 - y0, x1 - x0, 1)).astype(np.float32)
    atlas[y0:y1, x0:x1] = rub
    img = Image.fromarray((np.clip(atlas, 0, 1) * 255).astype(np.uint8))
    path = os.path.join(OUT, "TrashCan_Atlas.jpg")
    img.save(path, quality=92, optimize=True)
    print(path)


# Town utility atlas cells, pixel rects (x0, y0, x1, y1), y down — TownLevelBuilder.Util* mirror them.
UTILITY_CELLS = {
    "meters": (0, 0, 128, 256),        # meter bank (2 × 3 meters), procedural after REFs "multiple electric meters…"
    "enclosure": (128, 0, 320, 256),   # grey plastic enclosure, photo (REFs "utility box on brick wall RAW texture")
    "grey_side": (320, 0, 384, 256),   # its plain plastic, for the box sides / top (and the meter bank's)
    "rust": (384, 0, 584, 256),        # rusty panel with a high-voltage sign, procedural after REFs electricitybox1
    "rust_side": (584, 0, 648, 256),   # rusty sides
    "ac_front": (648, 0, 968, 256),    # condenser grille (REFs ac_texture), colour-matched to the fan panel's beige
    "fan": (0, 256, 256, 512),         # condenser fan seen from above (REFs ac_texture2)
    "ac_side": (256, 256, 512, 448),   # plain riveted panel (REFs ac_texture2, left panel mirrored)
}


def utility():
    """Town utility atlas 1024×512, colour (TownLevelBuilder: wall boxes on the back faces, rooftop condensers).
    The meter bank and the rusty panel are painted procedurally: their photo refs are watermarked stock previews."""
    from PIL import ImageDraw
    W, H = 1024, 512
    atlas = np.zeros((H, W, 3), np.float32)
    rng = np.random.default_rng(31)

    def cell(name):
        x0, y0, x1, y1 = UTILITY_CELLS[name]
        return x0, y0, x1 - x0, y1 - y0

    def put(name, a):
        x0, y0, w, h = cell(name)
        atlas[y0:y0 + h, x0:x0 + w] = np.clip(a, 0, 1)

    def photo(file, box, size):
        im = Image.open(ref(file)).convert("RGB").crop(box).resize(size, Image.LANCZOS)
        return np.asarray(im, dtype=np.float32) / 255.0

    def noise(h, w, radius, seed):
        r = np.random.default_rng(seed)
        n = blur_wrap(r.random((h, w)).astype(np.float32), radius)
        return (n - n.min()) / (np.ptp(n) + 1e-6)

    # ---- photos
    _, _, w, h = cell("enclosure")
    put("enclosure", photo("utility box on brick wall RAW texture.png", (11, 21, 211, 283), (w, h)))
    _, _, w, h = cell("grey_side")
    put("grey_side", photo("utility box on brick wall RAW texture.png", (60, 70, 160, 250), (w, h)))
    _, _, w, h = cell("fan")
    fan = photo("ac_texture2.png", (183, 9, 593, 419), (w, h))
    put("fan", fan)
    beige = photo("ac_texture2.png", (5, 15, 185, 420), (90, 200)).reshape(-1, 3).mean(0)
    _, _, w, h = cell("ac_side")
    panel = photo("ac_texture2.png", (5, 15, 185, 420), (w // 2, h))
    put("ac_side", np.concatenate([panel, panel[:, ::-1]], axis=1))
    _, _, w, h = cell("ac_front")
    front = photo("ac_texture.png", (0, 0, 482, 390), (w, h))
    white = front[:, int(w * 0.75):].reshape(-1, 3)
    white = white[white.mean(1) > 0.6].mean(0)                 # the photo's white casing
    put("ac_front", front / white * beige)

    # ---- meter bank (2 columns × 3 meters on a grey steel cabinet), drawn at 2× then reduced
    _, _, w, h = cell("meters")
    S = 2
    W2, H2 = w * S, h * S
    base = np.ones((H2, W2, 3), np.float32) * np.array((0.64, 0.67, 0.68), np.float32)
    base *= (0.92 + 0.12 * noise(H2, W2, 2.5, 5))[..., None]
    streak = noise(H2, W2 // 8, 1.0, 6)
    streak = np.asarray(Image.fromarray((streak * 255).astype(np.uint8)).resize((W2, H2), Image.BILINEAR), np.float32) / 255
    base *= (0.94 + 0.08 * streak)[..., None]
    img = Image.fromarray((np.clip(base, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    d.rectangle((0, 0, W2 - 1, H2 - 1), outline=(70, 74, 76), width=4)
    d.line((W2 // 2, 0, W2 // 2, H2), fill=(60, 64, 66), width=4)          # two cabinets side by side
    r = int(W2 * 0.19)
    for col in range(2):
        cx = int(W2 * (0.25 + 0.5 * col))
        for row in range(3):
            cy = int(H2 * (0.13 + 0.29 * row))
            d.ellipse((cx - r + 5, cy - r + 7, cx + r + 5, cy + r + 7), fill=(40, 42, 44))       # shadow
            d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(120, 124, 126), outline=(55, 58, 60), width=3)
            d.ellipse((cx - r + 7, cy - r + 7, cx + r - 7, cy + r - 7), fill=(205, 210, 212))     # glass
            d.rectangle((cx - r * 0.55, cy - r * 0.42, cx + r * 0.55, cy + r * 0.12), fill=(238, 238, 232))
            for k in range(4):                                                                       # dials
                dx = cx - r * 0.38 + k * r * 0.25
                d.ellipse((dx - 4, cy - r * 0.22 - 4, dx + 4, cy - r * 0.22 + 4), outline=(30, 30, 30), width=2)
            d.rectangle((cx - r * 0.35, cy + r * 0.25, cx + r * 0.35, cy + r * 0.42), fill=(250, 250, 250))
            d.arc((cx - r + 9, cy - r + 9, cx + r - 9, cy + r - 9), 200, 260, fill=(255, 255, 255), width=4)  # glint
            by = cy + r + 10                                                                         # disconnect block
            d.rectangle((cx - r * 0.45, by, cx + r * 0.45, by + r * 0.55), fill=(196, 186, 160), outline=(120, 92, 60), width=3)
            d.rectangle((cx - r * 0.95, by + 2, cx - r * 0.55, by + 12), fill=(245, 245, 240))           # METER n label
        d.rectangle((cx - r * 0.7, H2 - 58, cx - r * 0.05, H2 - 12), fill=(225, 230, 235))         # info plate
        d.rectangle((cx - r * 0.7, H2 - 58, cx - r * 0.05, H2 - 48), fill=(60, 120, 200))
    m = np.asarray(img.resize((w, h), Image.LANCZOS), dtype=np.float32) / 255.0
    grime = noise(h, w, 2.0, 8)
    m *= (1 - 0.25 * np.clip(np.linspace(-0.6, 1, h)[:, None] * grime, 0, 1))[..., None]
    put("meters", m)

    # ---- rusty panel: cream paint, rust blooms with vertical drips, moss at the foot, HV sign near the top
    def rusty(w, h, seed, sign):
        Sx = 2
        w2, h2 = w * Sx, h * Sx
        paint = np.ones((h2, w2, 3), np.float32) * np.array((0.86, 0.83, 0.71), np.float32)
        paint *= (0.93 + 0.1 * noise(h2, w2, 3, seed))[..., None]
        blooms = noise(h2, w2, 5, seed + 1)
        drips = noise(h2 // 12, w2, 1.2, seed + 2)
        drips = np.asarray(Image.fromarray((drips * 255).astype(np.uint8)).resize((w2, h2), Image.BICUBIC), np.float32) / 255
        # Blooms (thresholded blobs, more toward the top) bleeding into drips below them.
        top = np.linspace(1.0, 0.55, h2)[:, None]
        bloom = np.clip((blooms * top - 0.5) * 5.0, 0, 1)
        bleed = blur_wrap(bloom, 2)
        run = np.zeros_like(bleed)
        acc = np.zeros(w2, np.float32)
        for y in range(h2):                       # each bloom leaks down, fading
            acc = np.maximum(acc * 0.985, bleed[y])
            run[y] = acc
        rust_m = np.clip(bloom + run * np.clip((drips - 0.45) * 3.0, 0, 1) * 0.8, 0, 1)
        fine = noise(h2, w2, 0.8, seed + 3)
        rust_c = np.array((0.50, 0.27, 0.10), np.float32) + fine[..., None] * np.array((0.28, 0.17, 0.08), np.float32)
        a = paint * (1 - rust_m[..., None]) + rust_c * rust_m[..., None]
        moss = np.clip((np.linspace(-3.4, 0.35, h2)[:, None] + noise(h2, w2, 3, seed + 4) * 1.4 - 0.45) * 2.0, 0, 1)
        moss_c = np.array((0.42, 0.47, 0.22), np.float32) * (0.8 + 0.4 * fine[..., None])
        a = a * (1 - 0.6 * moss[..., None]) + moss_c * 0.6 * moss[..., None]
        img = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
        d = ImageDraw.Draw(img)
        d.rectangle((0, 0, w2 - 1, h2 - 1), outline=(80, 62, 40), width=4)
        if sign:
            sx0, sy0, sx1, sy1 = w2 * 0.26, h2 * 0.05, w2 * 0.8, h2 * 0.27
            d.rectangle((sx0, sy0, sx1, sy1), fill=(232, 230, 222), outline=(150, 140, 120), width=2)
            cx, cyb, cyt = (sx0 + sx1) / 2, sy1 - 8, sy0 + 8
            half = (cyb - cyt) * 0.62
            d.polygon([(cx, cyt), (cx + half, cyb), (cx - half, cyb)], fill=(20, 20, 20))
            k = 7
            d.polygon([(cx, cyt + k * 1.8), (cx + half - k * 1.6, cyb - k), (cx - half + k * 1.6, cyb - k)], fill=(250, 205, 20))
            hh = cyb - cyt
            bolt = [(cx + 3, cyt + hh * 0.30), (cx - 9, cyt + hh * 0.62), (cx + 1, cyt + hh * 0.60),
                    (cx - 5, cyt + hh * 0.86), (cx + 10, cyt + hh * 0.52), (cx, cyt + hh * 0.54)]
            d.polygon(bolt, fill=(15, 15, 15))
            d.rectangle((6, h2 * 0.45, 16, h2 * 0.53), fill=(150, 150, 150))   # latch
            d.ellipse((w2 * 0.1, h2 * 0.3, w2 * 0.1 + 8, h2 * 0.3 + 12), fill=(20, 20, 20))  # keyhole
        out = np.asarray(img.resize((w, h), Image.LANCZOS), dtype=np.float32) / 255.0
        if sign:  # rust creeping over the sign's edges too
            out = out * (1 - 0.35 * rust_m[::Sx, ::Sx, None] * (np.arange(h)[:, None, None] < h * 0.3))
        return out

    _, _, w, h = cell("rust")
    put("rust", rusty(w, h, 41, True))
    _, _, w, h = cell("rust_side")
    put("rust_side", rusty(w, h, 47, False))

    img = Image.fromarray((np.clip(atlas, 0, 1) * 255).astype(np.uint8))
    path = os.path.join(OUT, "Town_Utility.jpg")
    img.save(path, quality=92, optimize=True)
    print(path)


def galvanized():
    """Galvanized steel, greyscale 256 (TownLevelBuilder: conduits, drain pipes, roof vents, fence posts): REFs
    'galvanized conduit.jpg' with the tubes' light falloff removed (only the speckle and the streaks along the pipes
    stay — the meshes shade themselves), made to wrap. Streaks along V."""
    a = load("galvanized conduit.jpg")
    g = lum(a)
    g = g[: (g.shape[0] // 2) * 2, : (g.shape[1] // 2) * 2]
    # The tubes' shading is a per-column profile: take it out, keep the speckle and a little fine streaking.
    col = g.mean(axis=0, keepdims=True)
    fine = col - np.convolve(col[0], np.ones(9) / 9, mode="same")[None, :]
    g = np.clip(g - col + g.mean() + fine * 0.15, 0, 1)
    sq = min(g.shape)
    g = g[(g.shape[0] - sq) // 2:(g.shape[0] - sq) // 2 + sq, (g.shape[1] - sq) // 2:(g.shape[1] - sq) // 2 + sq]
    g = make_seamless(np.repeat(g[..., None], 3, -1))
    g = (g - g.mean()) * 0.8 + 0.72
    save(g, "Metal_Galvanized.jpg", grey=True, size=256)


# Signboards (TownLevelBuilder.Signs uses the same order): text, sub-line, background, text colour, border.
SIGNS = [
    ("HARDWARE", "TOOLS  PAINT  SUPPLIES", (0.10, 0.24, 0.16), (0.95, 0.90, 0.74), (0.85, 0.75, 0.45)),
    ("PHARMACY", "PRESCRIPTIONS", (0.94, 0.94, 0.92), (0.75, 0.08, 0.08), (0.75, 0.08, 0.08)),
    ("BAKERY", "FRESH BREAD DAILY", (0.55, 0.30, 0.16), (0.98, 0.90, 0.72), (0.98, 0.90, 0.72)),
    ("PAWN SHOP", "WE BUY GOLD", (0.95, 0.78, 0.12), (0.08, 0.08, 0.08), (0.08, 0.08, 0.08)),
    ("LAUNDROMAT", "OPEN 24 HOURS", (0.12, 0.30, 0.62), (0.96, 0.96, 0.96), (0.96, 0.96, 0.96)),
    ("BARBER", "SHAVE  CUT  STYLE", (0.10, 0.10, 0.12), (0.92, 0.92, 0.92), (0.80, 0.12, 0.12)),
    ("LIQUOR", "BEER  WINE  SPIRITS", (0.62, 0.06, 0.06), (0.98, 0.96, 0.90), (0.98, 0.96, 0.90)),
    ("MAPLE GARAGE", "AUTO REPAIR  TIRES  BRAKES", (0.78, 0.86, 0.84), (0.10, 0.20, 0.30), (0.10, 0.20, 0.30)),
    ("CINEMA", "NOW SHOWING", (0.08, 0.06, 0.10), (1.00, 0.82, 0.25), (1.00, 0.82, 0.25)),
    ("HOTEL", "VACANCY", (0.30, 0.10, 0.14), (0.98, 0.92, 0.80), (0.85, 0.70, 0.40)),
    ("SPORTING GOODS", "FISHING  CAMPING", (0.16, 0.34, 0.20), (0.98, 0.98, 0.95), (0.98, 0.98, 0.95)),
    ("BAR & GRILL", "COLD BEER", (0.14, 0.10, 0.08), (0.95, 0.45, 0.15), (0.95, 0.45, 0.15)),
    ("FOR LEASE", "CALL 555-0142", (0.96, 0.96, 0.94), (0.78, 0.10, 0.10), (0.78, 0.10, 0.10)),
    ("QUARANTINE", "KEEP OUT  BIOHAZARD", (0.98, 0.80, 0.08), (0.06, 0.06, 0.06), (0.06, 0.06, 0.06)),
    ("ROAD CLOSED", "NATIONAL GUARD", (0.94, 0.42, 0.06), (0.98, 0.98, 0.98), (0.98, 0.98, 0.98)),
    ("CAFE", "COFFEE  PIE", (0.20, 0.36, 0.40), (0.98, 0.94, 0.86), (0.98, 0.94, 0.86)),
]


def signs():
    """Signboard atlas 1024² for the Main Street shops: 2 columns × 8 rows of 512×128 boards (SIGNS order), painted
    look — flat background, inner border, big name (Unbounded) + small sub-line (Manrope), a light paint wear."""
    from PIL import ImageDraw, ImageFont
    big = "Assets/Fonts/Neon/Unbounded-ExtraBold.ttf"
    small = "Assets/Fonts/Neon/Manrope-ExtraBold.ttf"
    W, H = 512, 128
    atlas = Image.new("RGB", (1024, 1024))
    rng = np.random.default_rng(5)
    for i, (text, sub, bg, fg, border) in enumerate(SIGNS):
        c255 = lambda c: tuple(int(v * 255) for v in c)
        img = Image.new("RGB", (W, H), c255(bg))
        d = ImageDraw.Draw(img)
        d.rectangle((6, 6, W - 7, H - 7), outline=c255(border), width=4)
        size = 64
        while size > 20:
            f = ImageFont.truetype(big, size)
            box = d.textbbox((0, 0), text, font=f)
            if box[2] - box[0] <= W - 50 and box[3] - box[1] <= 62:
                break
            size -= 2
        box = d.textbbox((0, 0), text, font=f)
        tw, th = box[2] - box[0], box[3] - box[1]
        d.text(((W - tw) / 2 - box[0], 18 - box[1] + (62 - th) / 2), text, font=f, fill=c255(fg))
        fs = ImageFont.truetype(small, 20)
        sb = d.textbbox((0, 0), sub, font=fs)
        d.text(((W - (sb[2] - sb[0])) / 2 - sb[0], 92 - sb[1]), sub, font=fs, fill=c255(fg))
        a = np.asarray(img, dtype=np.float32) / 255.0
        # Paint wear: soft low-frequency fade + speckles.
        noise = blur_wrap(rng.normal(0, 1, (H, W)).astype(np.float32), 12)
        noise = noise / (np.abs(noise).max() + 1e-6)
        a = a * (1 - 0.08 * (noise[..., None] + 1) * 0.5) + 0.04
        speck = rng.random((H, W)) > 0.995
        a[speck] = a[speck] * 0.6 + 0.3
        img = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
        atlas.paste(img, ((i % 2) * W, (i // 2) * H))
    path = os.path.join(OUT, "Town_Signs.png")
    atlas.save(path, optimize=True)
    print(path)


# Painted stencil ads ("ghost signs") on the Main Street brick walls: (line 1, line 2, paint colour). Fictional names.
STENCILS = [
    ("MAPLE GARAGES", "TIRES · BATTERIES · TOWING", (0.93, 0.91, 0.84)),
    ("HOLT & SONS", "FEED · SEED · HARDWARE", (0.93, 0.91, 0.84)),
    ("ROOMS $2", "HOT BATHS · STEAM HEAT", (0.95, 0.86, 0.45)),
    ("DRINK FIZZ", "5¢ · ICE COLD", (0.93, 0.91, 0.84)),
]
STENCIL_CUT = set("ABDOPQR04689&$")   # glyphs whose counters get stencil bridges


def stencils():
    """Stencil ads atlas 1024², RGBA, 4 rows of 1024×256 (STENCILS order): two lines in a condensed heavy face (Impact),
    each glyph with closed counters cut by vertical stencil bridges, a soft overspray edge, chipped paint (alpha holes
    the brick shows through, used with alpha clip) and a little grime. Colour = paint, alpha = paint coverage."""
    from PIL import ImageDraw, ImageFont, ImageFilter
    font = "C:/Windows/Fonts/impact.ttf"
    W, H = 1024, 256
    rng = np.random.default_rng(11)
    atlas = Image.new("RGBA", (W, H * len(STENCILS)), (0, 0, 0, 0))

    def line(mask, text, y0, hmax, wmax):
        d = ImageDraw.Draw(mask)
        size = hmax * 2
        while size > 10:
            f = ImageFont.truetype(font, size)
            box = d.textbbox((0, 0), text, font=f)
            if box[2] - box[0] + len(text) * size * 0.06 <= wmax and box[3] - box[1] <= hmax:
                break
            size -= 2
        gap = size * 0.06
        widths = [d.textbbox((0, 0), ch, font=f)[2] for ch in text]
        total = sum(widths) + gap * (len(text) - 1)
        x = (W - total) / 2
        box = d.textbbox((0, 0), text, font=f)
        th = box[3] - box[1]
        for ch, w in zip(text, widths):
            d.text((x, y0 + (hmax - th) / 2 - box[1]), ch, font=f, fill=255)
            if ch.upper() in STENCIL_CUT:  # vertical bridges through the counters, top and bottom
                cx = x + w / 2
                bw = max(2, size * 0.05)
                for yy in (y0 + (hmax - th) / 2, y0 + (hmax + th) / 2 - th * 0.3):
                    d.rectangle((cx - bw / 2, yy, cx + bw / 2, yy + th * 0.3), fill=0)
            x += w + gap

    for i, (big, small, paint) in enumerate(STENCILS):
        mask = Image.new("L", (W, H), 0)
        line(mask, big, 22, 140, W - 60)
        line(mask, small, 176, 58, W - 160)
        d = ImageDraw.Draw(mask)
        d.rectangle((150, 166, W - 150, 170), fill=255)  # painted rule between the lines
        m = np.asarray(mask.filter(ImageFilter.GaussianBlur(1.2)), dtype=np.float32) / 255  # overspray
        # Chipped paint: low-frequency fade + flakes; mostly intact so the text reads.
        fade = blur_wrap(rng.normal(0, 1, (H, W)).astype(np.float32), 40)
        fade = fade / (np.abs(fade).max() + 1e-6)
        flakes = blur_wrap(rng.normal(0, 1, (H, W)).astype(np.float32), 3)
        flakes = flakes / (np.abs(flakes).max() + 1e-6)
        wear = 0.25 + 0.45 * fade + 0.5 * flakes          # > 0.5 → paint gone
        alpha = m * np.clip((0.72 - wear) * 6, 0, 1)
        grime = 0.82 + 0.18 * (1 - np.clip(fade * 0.5 + 0.5, 0, 1))
        rgb = np.array(paint, dtype=np.float32)[None, None, :] * grime[..., None]
        rgba = np.dstack([rgb, alpha])
        atlas.paste(Image.fromarray((np.clip(rgba, 0, 1) * 255).astype(np.uint8), "RGBA"), (0, i * H))
    path = os.path.join(OUT, "Town_Stencils.png")
    atlas.save(path, optimize=True)
    print(path)


def sandbags():
    """Sandbag wall (Assets/REFs/Textures/sandbags_texture.jpg): square crop, greyscale, light falloff flattened, wrapped;
    tinted per material (khaki), 256. About 9 rows of bags per tile (≈ 1.4 m)."""
    a = load("sandbags_texture.jpg")
    h = a.shape[0]
    x0 = (a.shape[1] - h) // 2
    a = a[:, x0:x0 + h]
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 50, keep=0.15)
    save(make_seamless(a), "Sandbags.jpg", grey=True, size=256)


# Atlas cells of the fake (non-opening) doors / windows on the Main Street facades: (file, crop l, t, r, b in fractions).
# Order = TownLevelBuilder DoorCells / WindowCells.
DOORS = [
    ("door1.png", 0.0, 0.0, 1.0, 1.0),                 # pale blue steel, padlock hasp
    ("door2.png", 0.0, 0.0, 1.0, 1.0),                 # grey steel, rust streaks
    ("door3_in_red_bricks.png", 0.03, 0.0, 1.0, 1.0),  # grey steel, sticker (brick strip on the left cut off)
    ("door4.png", 0.0, 0.0, 1.0, 1.0),                 # green panel door with a louvre
]
WINDOWS = [
    ("window1.png", 0.0, 0.0, 1.0, 1.0),  # closed louvred shutters
    ("window2.png", 0.0, 0.0, 1.0, 1.0),  # wooden sash, 6 over 6
    ("window3.png", 0.0, 0.0, 1.0, 1.0),  # wooden sash, cracked pane
    ("window4.png", 0.0, 0.0, 1.0, 1.0),  # boarded up
    ("window5.png", 0.0, 0.0, 1.0, 1.0),  # dark casement
]


def facade_atlas(cells, name, w=1024, h=512):
    """Atlas of n equal cells side by side (cell i = u in [i/n, (i+1)/n], full v), each photo stretched to its cell;
    the builder sizes each quad by the photo's own aspect, so nothing looks squashed. A light flatten of the photo
    lighting, a little desaturation, JPG."""
    n = len(cells)
    atlas = Image.new("RGB", (w, h))
    for i, (f, l, t, r, b) in enumerate(cells):
        im = Image.open(ref(f)).convert("RGB")
        iw, ih = im.size
        im = im.crop((int(iw * l), int(ih * t), int(iw * r), int(ih * b)))
        x0, x1 = round(i * w / n), round((i + 1) * w / n)
        a = np.asarray(im.resize((x1 - x0, h), Image.LANCZOS), dtype=np.float32) / 255.0
        g = lum(a)[..., None]
        a = g + (a - g) * 0.9
        atlas.paste(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), (x0, 0))
        print(f"  {f}: aspect {im.size[0] / im.size[1]:.3f}")
    path = os.path.join(OUT, name)
    atlas.save(path, quality=90, optimize=True)
    print(path)


def town_doors():
    facade_atlas(DOORS, "Town_Doors.jpg")


def town_windows():
    facade_atlas(WINDOWS, "Town_Windows.jpg")


# Town sewer atlas (TownLevelBuilder SewerCells): 1024×256, 4 cells of 256 + 1 wide cell; no alpha — the builder maps
# each cell onto a disc / rectangle of its own shape, so the photo backgrounds are cropped away, never clipped.
#   u 0.00–0.25  round manhole cover (REFs/Props/Sewer2, circle inscribed in the cell)
#   u 0.25–0.50  square rusty alley drain (REFs/Props/SewerSmall1)
#   u 0.50–1.00  long kerb-side storm grate (REFs/Props/Sewer1), v 0.5 ± 0.5 * 157/256 (aspect 3.26 : 1)
SEWER_STORM_H = 157


def sewer():
    """Sewer covers for the Main Street / Curfew roads and alleys (replacing the flat black discs and puddles)."""
    atlas = np.full((256, 1024, 3), 0.12, dtype=np.float32)

    def crop(name, box, size):
        im = Image.open(ref(name)).convert("RGB").crop(box).resize(size, Image.LANCZOS)
        a = np.asarray(im, dtype=np.float32) / 255.0
        g = lum(a)[..., None]
        return np.clip(g + (a - g) * 0.85, 0, 1)   # a touch less saturated, like the other town textures

    # Manhole: circle centre (177, 178), r ≈ 135 in the 352² photo; the square around it, the corners (outside the
    # disc the builder draws) filled with the rim colour so the mips don't pull in the checkerboard.
    m = crop("Sewer2.jpg", (42, 43, 312, 313), (256, 256))
    yy, xx = np.mgrid[0:256, 0:256]
    rr = np.hypot(xx - 127.5, yy - 127.5)
    rim = m[(rr > 118) & (rr < 124)].mean(0)
    m[rr > 124] = rim
    atlas[:, 0:256] = m
    # Square drain: grate 23..523 × 27..527 in the 554² photo, inset past the white corners.
    atlas[:, 256:512] = crop("SewerSmall1.jpg", (30, 34, 516, 520), (256, 256))
    # Storm grate: frame 40..842 × 51..297 (checkerboard around it cut off).
    y0 = (256 - SEWER_STORM_H) // 2
    atlas[y0:y0 + SEWER_STORM_H, 512:1024] = crop("Sewer1.jpg", (41, 52, 842, 297), (512, SEWER_STORM_H))
    path = os.path.join(OUT, "Town_Sewer.jpg")
    Image.fromarray((atlas * 255).astype(np.uint8)).save(path, quality=92, optimize=True)
    print(path)


# Warning signs + barrier tape atlas (WarningKit.SignCell / TapeRow), 1024×512, no alpha:
#   top half    4 cells of 256²: CAUTION (REFs/Props/warning_sign), DANGER (warning_sign2), RESTRICTED AREA BIOHAZARD
#               (warningSign2), plain galvanised grey (the sign backs); each sign stretched to its square cell — the
#               quads are sized by the photo's own aspect (WarningKit.SignAspects), so nothing looks squashed.
#   bottom half 4 tape rows of 1024×64, each exactly 2 (or 8) pattern periods long → a tape repeats seamlessly along
#               its length in segments of one row: /// CAUTION ⚠, /// KEEP OUT ⚠, /// WARNING ⚠, KEEP OUT (hatched).
WARNING_SIGNS = [
    ("warning_sign.jpg", (11, 12, 468, 337)),     # checkerboard around it cut off
    ("warning_sign2.jpg", (38, 22, 478, 326)),
    ("warningSign2.png", (21, 22, 618, 458)),     # just outside the black rounded border
]
# (y0, y1, x0, period px, periods) in warning_tape.png; periods measured by autocorrelation along the strip.
WARNING_TAPES = [
    (75, 104, 30, 223, 2),
    (180, 209, 30, 223, 2),
    (285, 312, 30, 223, 2),
    (108, 135, 40, 59.5, 8),
]


def warning():
    atlas = np.zeros((512, 1024, 3), dtype=np.float32)
    for i, (f, box) in enumerate(WARNING_SIGNS):
        im = Image.open(ref(f)).convert("RGB").crop(box).resize((256, 256), Image.LANCZOS)
        atlas[0:256, i * 256:(i + 1) * 256] = np.asarray(im, dtype=np.float32) / 255.0
    rng = np.random.default_rng(3)
    grey = 0.55 + 0.04 * blur_wrap(rng.standard_normal((256, 256)).astype(np.float32), 6)[..., None]
    atlas[0:256, 768:1024] = np.clip(grey * np.array([0.98, 1.0, 1.02]), 0, 1)
    tape = Image.open(ref("warning_tape.png")).convert("RGB")
    for i, (y0, y1, x0, period, n) in enumerate(WARNING_TAPES):
        strip = tape.crop((x0, y0, x0 + int(round(period * n)), y1)).resize((1024, 64), Image.LANCZOS)
        atlas[256 + i * 64:256 + (i + 1) * 64] = np.asarray(strip, dtype=np.float32) / 255.0
    path = os.path.join(OUT, "Warning_Atlas.png")
    Image.fromarray((np.clip(atlas, 0, 1) * 255).astype(np.uint8)).save(path, optimize=True)
    print(path)


def snow():
    """Fresh snow (REFs/Textures/snow.jpg, 447², near white and almost flat): colour-neutral, 512. The soft relief is
    amplified, otherwise it vanishes from the top-down camera; mean about 0.88, tinted per material (Snow_Ground)."""
    a = load("snow.jpg")
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 60, keep=0.3)
    a = np.clip(0.88 + (a - a.mean()) * 2.4, 0, 1)
    save(make_seamless(a), "Snow.jpg", grey=True)


def bark():
    """Tree bark (REFs/Textures/bark-texture-seamless.jpg, 280², seamless): greyscale (tinted per material), 256, grain
    along V. The seamless source is only levelled and resampled, not re-blended."""
    a = load("bark-texture-seamless.jpg")
    a = np.repeat(lum(a)[..., None], 3, -1)
    a = flatten(a, 30, keep=0.3)
    a = np.clip(0.62 + (a - a.mean()) * 1.15, 0, 1)
    save(a, "Bark.jpg", grey=True, size=256)


# Rows of tire_prints_ref.png (y0, y1): four different treads.
TIRE_ROWS = [(317, 387), (415, 487), (219, 290), (121, 192)]


def tire_tracks():
    """Tire prints (REFs/Textures/tire_prints_ref.png): 512×256 RGBA, 4 treads of 64 px stacked, running along U and
    wrapping on it; alpha = rubber (white RGB, the colour comes from the mesh). Each row keeps 4 px clear at its top and
    bottom so the mips don't bleed into the neighbour. Used by TireTracks.cs (one tread = 0.25 m × 2 m)."""
    src = np.asarray(Image.open(ref("tire_prints_ref.png")).convert("L"), dtype=np.float32) / 255.0
    ink = 1 - src
    atlas = np.zeros((256, 512), np.float32)
    for i, (y0, y1) in enumerate(TIRE_ROWS):
        row = ink[y0:y1, 48:562]  # without the torn ends
        row = make_seamless_x(row)
        img = Image.fromarray((np.clip(row, 0, 1) * 255).astype(np.uint8)).resize((512, 56), Image.LANCZOS)
        atlas[i * 64 + 4:i * 64 + 60] = np.asarray(img, dtype=np.float32) / 255.0
    rgba = np.ones((256, 512, 4), np.float32)
    rgba[..., 3] = atlas
    path = os.path.join(OUT, "Tire_Tracks.png")
    Image.fromarray((rgba * 255).astype(np.uint8)).save(path, optimize=True)
    print(path)


def make_seamless_x(a):
    """make_seamless along X only, for a single-channel strip."""
    n = a.shape[1]
    d = np.abs(np.linspace(-1, 1, n))
    m = np.clip((d - 0.7) / 0.28, 0, 1)
    m = (m * m * (3 - 2 * m))[None, :]
    return a * (1 - m) + np.roll(a, n // 2, axis=1) * m


ALL = {
    "concrete": concrete,
    "asphalt": asphalt,
    "tile_white": tile_white,       # white square tiles, 8×8 per texture
    "tile_broken": tile_broken,     # yellow glazed tiles with broken cells (brick / plaster), 8×8, colour kept
    "painted_wood": painted_wood,   # white-painted old wood, 256
    "grass": grass,                 # lawn grass, colour-neutralised (tinted per material), 256
    "hedge": hedge,                 # hedge leaves (ArtSource bush.jpg), colour-neutralised (tinted per material), 256
    "brick_red": brick_red,         # old red brick, colour, 512 (Main Street)
    "brick_painted": brick_painted, # painted brick, greyscale (tinted), 256
    "metal_corrugated": metal_corrugated,  # corrugated sheet, greyscale, 256 (shutters, garage doors, Dinery kitchen)
    "glass_frosted": glass_frosted, # rippled glass, greyscale, 256 (shop windows)
    "roof_clay": roof_clay,         # clay tiles, colour, 256
    "dumpster": dumpster,           # dumpster atlas, 512 (DumpsterBuilder)
    "signs": signs,                 # Main Street signboard atlas, 1024
    "stencils": stencils,           # Main Street stencil ads on brick walls (RGBA, alpha clip), 1024
    "sandbags": sandbags,           # sandbag wall, greyscale (tinted), 256 (Main Street barricades)
    "town_doors": town_doors,       # fake steel back doors atlas, 4 × 256×512 (Main Street)
    "town_windows": town_windows,   # facade windows atlas, 5 cells, 1024×512 (Main Street)
    "sewer": sewer,                 # manhole / alley drain / storm grate atlas, 1024×256 (Main Street, Curfew)
    "warning": warning,             # warning signs + barrier tape atlas, 1024×512 (WarningKit)
    "trash_cans": trash_cans,       # wheelie bin atlas (green + grey + rubber), 1024×512 (Prop_TrashCans)
    "utility": utility,             # wall meter / enclosure / rusty panel + rooftop condenser atlas, 1024×512 (Main Street)
    "snow": snow,                   # fresh snow, greyscale (tinted), 512 (winter level)
    "bark": bark,                   # tree bark, greyscale (tinted), 256 (bare trees, suburb trees)
    "tire_tracks": tire_tracks,     # 4 tire treads, alpha, 512×256 (TireTracks.cs)
    "galvanized": galvanized,       # galvanized steel, greyscale (tinted), 256 (pipes, vents, fence posts)
}

if __name__ == "__main__":
    # No arguments: every texture; otherwise only the named ones (e.g. `painted_wood`).
    import sys
    for name in sys.argv[1:] or list(ALL):
        ALL[name]()
