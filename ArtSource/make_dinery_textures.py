"""Diner props textures: ArtSource/Textures/Dinery → Assets/Textures/Dinery (256², PNG).

Run from the repo root:  py -I ArtSource/make_dinery_textures.py
- The pictures of ArtSource/Textures/Dinery, scaled down to 256 (alpha kept): booth vinyl, table top, plate, mug atlas,
  decals of broken glass and broken plates.
- Dinery_Sofa_2 (plain leather of the seats and the edges of the backs): made seamless and evenly lit, its colour brought to that of
  Dinery_Sofa_1 (the channels of the backs); Dinery_Sofa_1_Normal: the channels as round ribs plus the grain of the picture.
- Dinery_window_broken.png, drawn here: a pane knocked out — a jagged hole in the middle, teeth of glass left in the frame,
  bright broken edges and a few cracks. One window of the diner wears it (DinerProps.BrokenWindow).
- Dinery_menu_1..3.png (512 × 300), drawn here: the chalk menu boards over the counter, items and prices in a handwritten
  Windows font (Segoe Print), smudged chalk dust on dark green slate.
- The outside of the diner (T-011, ArtSource/DineryExterior.md): Dinery_Signs_v3 (1024², the atlas of signs), Dinery_Signs_Glow
  (its emission: neon tubes and the letters of OPEN 24/7), Dinery_Door_Glow (the lit room through the crack of the door), Dinery_Canvas
  (512², awning cloth, tiles), Dinery_Rust (512 × 128, grime along the plinth: Assets/REFs/Textures/rusty_edge1.png, whose
  "transparent" checkerboard is painted into opaque pixels, so the mask is made here from brightness).
Used by DinerProps (Tools ▸ Crowds ▸ Content ▸ Build Diner Props) and the diner level / cutscene builders.
"""
import math
import os
import random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SRC = "ArtSource/Textures/Dinery"
OUT = "Assets/Textures/Dinery"
SIZE = 256

PICTURES = [
    "Dinery_Sofa_1",
    "Dinery_table_surface",
    "Dinery_plate",
    "Dinery_plate_broken",
    "Dinery_mug",
    "Dinery_glass_broken",
    "Dinery_glass_broken_2",
]


def scale(name):
    im = Image.open(os.path.join(SRC, name + ".png"))
    im = im.convert("RGBA" if im.mode in ("RGBA", "LA", "P") else "RGB")
    if im.mode == "RGBA":
        # Premultiplied resize: the colour of transparent pixels doesn't bleed into the edges.
        a = np.asarray(im, dtype=np.float32) / 255.0
        a[..., :3] *= a[..., 3:]
        small = np.asarray(Image.fromarray((a * 255).astype(np.uint8)).resize((SIZE, SIZE), Image.LANCZOS), dtype=np.float32) / 255.0
        alpha = small[..., 3:]
        small[..., :3] = np.where(alpha > 0, small[..., :3] / np.maximum(alpha, 1e-4), 0)
        small = Image.fromarray((np.clip(small, 0, 1) * 255).astype(np.uint8))
    else:
        small = im.resize((SIZE, SIZE), Image.LANCZOS)
    small.save(os.path.join(OUT, name + ".png"))


def blur_wrapped(a, r):
    """Gaussian blur of a tile that repeats."""
    h, w = a.shape[:2]
    fy, fx = np.fft.fftfreq(h)[:, None], np.fft.fftfreq(w)[None, :]
    k = np.exp(-2 * (math.pi * r) ** 2 * (fx ** 2 + fy ** 2))
    if a.ndim == 3:
        k = k[..., None]
    return np.real(np.fft.ifft2(np.fft.fft2(a, axes=(0, 1)) * k, axes=(0, 1)))


def leather():
    target = np.asarray(Image.open(os.path.join(OUT, "Dinery_Sofa_1.png")).convert("RGB"), dtype=np.float32).mean((0, 1))
    im = np.asarray(Image.open(os.path.join(SRC, "Dinery_Sofa_2.png")).convert("RGB").resize((SIZE + 48, SIZE + 48), Image.LANCZOS), dtype=np.float32)
    # The edges run over into the other side.
    for axis in (0, 1):
        im = np.moveaxis(im, axis, 0)
        t = np.linspace(0, 1, 48)[:, None, None]
        im = np.concatenate([im[:48] * t + im[SIZE:] * (1 - t), im[48:SIZE]])
        im = np.moveaxis(im, 0, axis)
    im = im - (blur_wrapped(im, 26) - im.mean((0, 1))) * 0.8  # the light of the photo would show the repeats
    im *= target / im.mean((0, 1))
    Image.fromarray(im.clip(0, 255).astype(np.uint8)).save(os.path.join(OUT, "Dinery_Sofa_2.png"))


def channels_normal():
    im = np.asarray(Image.open(os.path.join(OUT, "Dinery_Sofa_1.png")).convert("L"), dtype=np.float32) / 255.0
    # The seams are the dark lines: one per fifth of the picture, the outer one on its edge.
    dark = im.mean(0)
    seams = [0]
    for k in range(1, 5):
        c = round(k * SIZE / 5)
        seams.append(c - 8 + int(np.argmin(dark[c - 8:c + 9])))
    seams.append(SIZE)
    x = np.arange(SIZE) + 0.5
    height = np.zeros(SIZE)
    for a, b in zip(seams, seams[1:]):
        inside = (x > a) & (x < b)
        u = (x[inside] - a) / (b - a) * 2 - 1
        height[inside] = (1 - np.abs(u) ** 2.6) ** 0.6 * 13  # px: a rib is 51 px wide
    rib = np.repeat(height[None, :], SIZE, 0)
    grain = (im - blur_wrapped(im, 3)) * 5
    h = blur_wrapped(rib + grain, 0.7)
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / 2
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / 2
    n = np.dstack([-dx, dy, np.ones_like(h)])  # OpenGL: green up
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    Image.fromarray(((n * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8)).save(os.path.join(OUT, "Dinery_Sofa_1_Normal.png"))
    print("seams", seams)


def signs_glow():
    """Where the signs shine (Dinery_Signs_Glow, emission ×3 in the material): tubes of neon and the letters of OPEN 24/7 at
    full, bright enough for the bloom; the painted boards at about what they had when the whole atlas glowed evenly."""
    im = Image.open(os.path.join(SRC, "Dinery_Signs_v3.png")).convert("RGB")
    rgb = np.asarray(im, dtype=np.float32) / 255.0
    out = rgb * 0.62  # in linear light a third
    h, w = rgb.shape[:2]
    y, x = np.mgrid[0:h, 0:w] * (1254.0 / w)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]

    def tube(where, strength, colour):
        # A little wider than painted: seen from the camera of the game the tubes are a few pixels thin.
        s = Image.fromarray((np.clip(strength * where, 0, 1) * 255).astype(np.uint8))
        s = s.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(1.2))
        s = np.asarray(s, dtype=np.float32)[..., None] / 255.0
        return s, np.asarray(colour, dtype=np.float32)

    oval = ((x - 917) / 205) ** 2 + ((y - 1077) / 150) ** 2 < 1
    out[oval] = 0
    layers = [tube(oval & (r > b), (r - 0.62) / 0.25, (1.0, 0.2, 0.17)),
              tube(oval & (b >= r) & (b - r > 0.12), (b - 0.55) / 0.25, (0.12, 0.95, 1.0))]
    # The red outline of the name board and of the cup: brighter than any paint of theirs.
    name = y < 305
    cup = (y > 425) & (y < 668) & (x > 800) & (x < 1060)
    neon = (r > 0.9) & (r - g > 0.25) & (r - b > 0.25)
    layers.append(tube((name | cup) & neon, np.ones_like(r), (1.0, 0.24, 0.2)))
    for s, colour in layers:
        out = out * (1 - s) + s * colour
    Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS).save(os.path.join(OUT, "Dinery_Signs_Glow.png"))


def door_glow():
    """What one sees of the lamplit room through the crack of the front door (K2): an even orange, a little deeper at the floor and at
    the ceiling. 2 m high, its bottom = the floor."""
    y = np.linspace(2.04, 0.1, 256)[:, None]
    x = np.linspace(-1, 1, 32)[None, :]
    light = (0.86 - 0.12 * ((y - 1.07) / 0.97) ** 2) * (1 - 0.08 * x ** 2)
    rgb = light[..., None] * np.array([0.95, 0.56, 0.26])
    Image.fromarray((np.clip(rgb, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUT, "Dinery_Door_Glow.png"))


def exterior():
    signs_glow()
    door_glow()
    for name, size in (("Dinery_Signs_v3", 1024), ("Dinery_Canvas", 512)):
        Image.open(os.path.join(SRC, name + ".png")).convert("RGB").resize((size, size), Image.LANCZOS).save(os.path.join(OUT, name + ".png"))
    rgb = np.asarray(Image.open("Assets/REFs/Textures/rusty_edge1.png").convert("RGB"), dtype=np.float32)
    # The checkerboard is light (about 204 and 255), the grime is dark.
    alpha = np.clip((185.0 - rgb.max(2)) / 70.0, 0, 1)
    dirt = (rgb * alpha[..., None]).sum((0, 1)) / alpha.sum()
    solid = rgb * alpha[..., None] + dirt * (1 - alpha[..., None])  # no light fringe round the specks
    out = np.dstack([solid, alpha * 255]).clip(0, 255).astype(np.uint8)
    Image.fromarray(out, "RGBA").resize((512, 128), Image.BILINEAR).save(os.path.join(OUT, "Dinery_Rust.png"))


def box_radius(angle):
    """Distance from the centre to the edge of the unit square (half-size 1) along an angle."""
    c, s = abs(math.cos(angle)), abs(math.sin(angle))
    return 1.0 / max(c, s)


def broken_window():
    big = 1024
    rnd = random.Random(7)
    glass = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    hole = []
    n = 34
    for k in range(n):
        a = 2 * math.pi * k / n + rnd.uniform(-0.05, 0.05)
        edge = box_radius(a)
        # Long teeth and short ones by turns, one big piece left in a corner.
        share = rnd.uniform(0.62, 0.8) if k % 2 == 0 else rnd.uniform(0.86, 0.97)
        if 3 <= k <= 6:
            share *= 0.72
        r = edge * share
        hole.append((big / 2 + math.cos(a) * r * big / 2, big / 2 - math.sin(a) * r * big / 2))
    d = ImageDraw.Draw(glass)
    d.rectangle((0, 0, big, big), fill=(190, 215, 220, 105))
    d.polygon(hole, fill=(0, 0, 0, 0))
    # Cracks running from the broken edge into what is left.
    for k in range(0, n, 3):
        x, y = hole[k]
        a = math.atan2(-(y - big / 2), x - big / 2) + rnd.uniform(-0.3, 0.3)
        pts = [(x, y)]
        for _ in range(4):
            x += math.cos(a) * rnd.uniform(30, 70)
            y -= math.sin(a) * rnd.uniform(30, 70)
            a += rnd.uniform(-0.4, 0.4)
            pts.append((x, y))
        d.line(pts, fill=(240, 250, 255, 200), width=3)
    # The broken edge catches the light.
    d.line(hole + [hole[0]], fill=(245, 252, 255, 235), width=7)
    glass = glass.filter(ImageFilter.GaussianBlur(1.2))
    glass.resize((SIZE, SIZE), Image.LANCZOS).save(os.path.join(OUT, "Dinery_window_broken.png"))


MENU_BOARDS = [
    ("BREAKFAST", [("Pancakes", "4.50"), ("Eggs & Bacon", "5.95"), ("French Toast", "4.75"), ("Hash Browns", "2.25"), ("Waffles", "4.25")]),
    ("BURGERS", [("Cheeseburger", "6.50"), ("Double Burger", "8.25"), ("Chili Dog", "4.95"), ("Fries", "2.00"), ("Onion Rings", "2.75")]),
    ("PIE & DRINKS", [("Apple Pie", "2.75"), ("Cherry Pie", "2.95"), ("Milkshake", "3.50"), ("Coffee  refills free", "1.25"), ("Soda", "1.50")]),
]


def font(size, bold=False):
    name = "segoeprb.ttf" if bold else "segoepr.ttf"
    for path in (os.path.join(os.environ.get("WINDIR", "C:/Windows"), "Fonts", name), name):
        try:
            return ImageFont.truetype(path, size)
        except OSError:
            pass
    return ImageFont.load_default()


def menu_boards():
    w, h = 512, 300
    rnd = random.Random(7)
    for n, (title, items) in enumerate(MENU_BOARDS, 1):
        slate = np.zeros((h, w, 3), np.float32) + np.array([22, 34, 28], np.float32)
        slate += np.array(Image.effect_noise((w, h), 18).convert("L"), np.float32)[..., None] * 0.12 - 2.0
        img = Image.fromarray(np.clip(slate, 0, 255).astype(np.uint8))
        chalk = Image.new("L", (w, h), 0)
        d = ImageDraw.Draw(chalk)
        for _ in range(9):  # wiped-off smears of old writing
            x, y = rnd.randrange(w), rnd.randrange(h)
            d.ellipse((x - 70, y - 14, x + 70, y + 14), fill=22)
        chalk = chalk.filter(ImageFilter.GaussianBlur(9))
        d = ImageDraw.Draw(chalk)
        big, small = font(34, True), font(23)
        tw = d.textlength(title, font=big)
        d.text(((w - tw) / 2, 10), title, font=big, fill=235)
        d.line((w / 2 - tw / 2, 58, w / 2 + tw / 2, 60), fill=170, width=2)
        for i, (item, price) in enumerate(items):
            y = 74 + i * 43
            d.text((26, y), item, font=small, fill=215)
            pw = d.textlength(price, font=small)
            d.text((w - 26 - pw, y), price, font=small, fill=230)
            x0, x1 = 30 + d.textlength(item, font=small), w - 34 - pw
            for x in range(int(x0), int(x1), 9):  # dotted leader
                d.point((x, y + 26), fill=120)
        # Chalk is grainy: break the strokes up a little.
        grain = np.array(Image.effect_noise((w, h), 60).convert("L"), np.float32) / 255.0
        a = np.array(chalk, np.float32) / 255.0 * np.clip(0.55 + grain * 0.6, 0, 1)
        out = np.array(img, np.float32) * (1 - a[..., None]) + np.array([236, 234, 222], np.float32) * a[..., None]
        Image.fromarray(np.clip(out, 0, 255).astype(np.uint8)).save(os.path.join(OUT, f"Dinery_menu_{n}.png"))


def booths():
    leather()
    channels_normal()


def main():
    os.makedirs(OUT, exist_ok=True)
    for name in PICTURES:
        scale(name)
    booths()
    broken_window()
    menu_boards()
    exterior()
    print("written:", sorted(os.listdir(OUT)))


if __name__ == "__main__":
    main()
