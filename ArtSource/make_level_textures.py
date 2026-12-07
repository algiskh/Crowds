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


# ---------------------------------------------------------------- town (Main Street level) + props

ART = "ArtSource/Textures"


def load_art(name):
    return np.asarray(Image.open(os.path.join(ART, name)).convert("RGB"), dtype=np.float32) / 255.0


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
    """Dumpster atlas 512² (DumpsterBuilder UV rects): top half = front panel (Assets/REFs/dumpster.jpg, stickers and
    graffiti), bottom-left = side panel (dumpster3.jpg plain green steel, colour-matched to the front), bottom-right
    top = lid (the photo's ribbed black lids, stretched), bottom-right bottom = dark steel (rims, wheels, pockets)."""
    front_src = Image.open(os.path.join(REFS, "dumpster.jpg")).convert("RGB")
    front = np.asarray(front_src.crop((54, 182, 395, 336)).resize((512, 256), Image.LANCZOS), dtype=np.float32) / 255.0
    lid = np.concatenate([dumpster_lid()] * 2, axis=1)  # two lids side by side, 128 px each
    side_src = Image.open(os.path.join(REFS, "dumpster3.jpg")).convert("RGB")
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


def sandbags():
    """Sandbag wall (Assets/REFs/sandbags_texture.jpg): square crop, greyscale, light falloff flattened, wrapped;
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
        im = Image.open(os.path.join(REFS, f)).convert("RGB")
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


ALL = {
    "concrete": concrete,
    "asphalt": asphalt,
    "tile_white": tile_white,       # white square tiles, 8×8 per texture
    "tile_broken": tile_broken,     # yellow glazed tiles with broken cells (brick / plaster), 8×8, colour kept
    "painted_wood": painted_wood,   # white-painted old wood, 256
    "grass": grass,                 # lawn grass, colour-neutralised (tinted per material), 256
    "brick_red": brick_red,         # old red brick, colour, 512 (Main Street)
    "brick_painted": brick_painted, # painted brick, greyscale (tinted), 256
    "metal_corrugated": metal_corrugated,  # corrugated sheet, greyscale, 256 (shutters, garage doors, Dinery kitchen)
    "glass_frosted": glass_frosted, # rippled glass, greyscale, 256 (shop windows)
    "roof_clay": roof_clay,         # clay tiles, colour, 256
    "dumpster": dumpster,           # dumpster atlas, 512 (DumpsterBuilder)
    "signs": signs,                 # Main Street signboard atlas, 1024
    "sandbags": sandbags,
    "town_doors": town_doors,       # fake steel back doors atlas, 4 × 256×512 (Main Street)
    "town_windows": town_windows,   # facade windows atlas, 5 cells, 1024×512 (Main Street)           # sandbag wall, greyscale (tinted), 256 (Main Street barricades)
}

if __name__ == "__main__":
    # No arguments: every texture; otherwise only the named ones (e.g. `painted_wood`).
    import sys
    for name in sys.argv[1:] or list(ALL):
        ALL[name]()
