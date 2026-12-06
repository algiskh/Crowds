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
OUT = "Assets/Textures"
SIZE = 512


def load(name):
    return np.asarray(Image.open(os.path.join(REFS, name)).convert("RGB"), dtype=np.float32) / 255.0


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


ALL = {
    "concrete": concrete,
    "asphalt": asphalt,
    "tile_white": tile_white,       # white square tiles, 8×8 per texture
    "tile_broken": tile_broken,     # yellow glazed tiles with broken cells (brick / plaster), 8×8, colour kept
    "painted_wood": painted_wood,   # white-painted old wood, 256
    "grass": grass,                 # lawn grass, colour-neutralised (tinted per material), 256
}

if __name__ == "__main__":
    # No arguments: every texture; otherwise only the named ones (e.g. `painted_wood`).
    import sys
    for name in sys.argv[1:] or list(ALL):
        ALL[name]()
