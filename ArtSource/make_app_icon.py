"""Android app icons from the loading-screen badge (Assets/Resources/UI/LoadingSpinner.png) → Assets/Sprites/AppIcon.

Run from the repo root:  py -I ArtSource/make_app_icon.py
- AppIcon_Legacy.png / AppIcon_Round.png (192): the badge on the neon night disc, for launchers without adaptive icons.
- AppIcon_Adaptive_Background.png (432): night violet (NeonPalette.Background) with a soft green glow in the middle.
- AppIcon_Adaptive_Foreground.png (432): the badge inside the 66/108 safe zone, so no launcher mask clips the gear.
Applied by Tools ▸ Crowds ▸ Android ▸ Apply Android Settings (AndroidBuild.ApplyIcons).
"""
import os
import numpy as np
from PIL import Image, ImageFilter

SRC = "Assets/Resources/UI/LoadingSpinner.png"
OUT = "Assets/Sprites/AppIcon"
BG = np.array([0x12, 0x0E, 0x1F], np.float32)
BG_LIGHT = np.array([0x2A, 0x20, 0x48], np.float32)
GLOW = np.array([0x4C, 0xE0, 0x5A], np.float32)


def badge():
    im = Image.open(SRC).convert("RGBA")
    return im.crop(im.split()[-1].getbbox())


def background(size, glow=0.35):
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)
    r = np.hypot(x - size / 2 + 0.5, y - size / 2 + 0.5) / (size / 2)
    t = np.clip(1 - r, 0, 1)[..., None]
    rgb = BG + (BG_LIGHT - BG) * t                       # lighter violet in the middle
    halo = np.exp(-((r / 0.42) ** 2))[..., None] * glow   # green glow behind the badge
    rgb = rgb + (GLOW - rgb) * halo
    return Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB").convert("RGBA")


def place(canvas, b, width):
    h = round(b.height * width / b.width)
    b = b.resize((width, h), Image.LANCZOS)
    canvas.alpha_composite(b, ((canvas.width - width) // 2, (canvas.height - h) // 2))
    return canvas


def disc_mask(size):
    m = Image.new("L", (size * 4, size * 4), 0)
    from PIL import ImageDraw
    ImageDraw.Draw(m).ellipse((0, 0, size * 4 - 1, size * 4 - 1), fill=255)
    return m.resize((size, size), Image.LANCZOS)


def main():
    os.makedirs(OUT, exist_ok=True)
    b = badge()
    # Adaptive: 108 dp canvas, 72 dp visible, 66 dp safe → badge ≈ 0.58 of the canvas (the gear teeth clear a circular mask).
    place(Image.new("RGBA", (432, 432), (0, 0, 0, 0)), b, 250).save(f"{OUT}/AppIcon_Adaptive_Foreground.png")
    background(432).convert("RGB").save(f"{OUT}/AppIcon_Adaptive_Background.png")
    # Legacy (square-ish) and round: badge on a night disc, transparent outside it.
    for name in ("Legacy", "Round"):
        size = 192
        icon = place(background(size, glow=0.3), b, int(size * 0.8))
        out = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        out.paste(icon, (0, 0), disc_mask(size))
        out.save(f"{OUT}/AppIcon_{name}.png")
    print("written to", OUT)


if __name__ == "__main__":
    main()
