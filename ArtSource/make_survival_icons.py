"""Menu icons of the survival levels = crops of real in-game shots (ArtSource/LevelShots/<Definition>.jpg, 1024 x 1024).

    python ArtSource/make_survival_icons.py   ->   Assets/Sprites/LevelIcons/<Definition>.png (512 x 512, rounded frame)

Then Tools > Crowds > Levels > Update Campaign (Order + Icons) imports them and assigns them to the definitions.
"""
import os
from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "ArtSource", "LevelShots")
DST = os.path.join(ROOT, "Assets", "Sprites", "LevelIcons")
SIZE, SS = 512, 4

# crop (x0, y0, side) in the 1024 shot, gamma (< 1 = brighter), saturation, contrast, frame colour
ICONS = {
    "Swarms": ((120, 150, 860), 0.74, 1.4, 1.2, (126, 168, 92)),
    "Dinery": ((36, 130, 885), 0.95, 1.25, 1.05, (226, 74, 58)),
    "NightScroll": ((150, 150, 760), 0.68, 1.25, 1.2, (150, 110, 230)),
}


def rounded(size, inset, radius):
    mask = Image.new("L", (size * SS, size * SS), 0)
    ImageDraw.Draw(mask).rounded_rectangle(
        [inset * SS, inset * SS, (size - inset) * SS - 1, (size - inset) * SS - 1], radius * SS, fill=255)
    return mask.resize((size, size), Image.LANCZOS)


def neon_sign(img):
    """The bloom washes the red DINERY letters out to pink: pull light pink back to red."""
    r, g, b = img.split()
    pink = ImageChops.subtract(r, ImageChops.lighter(g, b)).point(lambda v: min(255, max(0, v - 22) * 9))
    bright = g.point(lambda v: 255 if v > 95 else 0)
    mask = ImageChops.multiply(pink, bright)
    mask.paste(0, (0, int(img.height * 0.42), img.width, img.height))  # the sign only, not the zombies
    return Image.composite(Image.new("RGB", img.size, (224, 30, 36)), img, mask)


def build(name, crop, gamma, saturation, contrast, frame):
    img = Image.open(os.path.join(SRC, name + ".jpg")).convert("RGB")
    x, y, side = crop
    img = img.crop((x, y, x + side, y + side)).resize((SIZE, SIZE), Image.LANCZOS)
    if name == "Dinery":
        img = neon_sign(img)
    img = img.point([int(255 * (v / 255) ** gamma) for v in range(256)] * 3)
    img = ImageEnhance.Color(img).enhance(saturation)
    img = ImageEnhance.Contrast(img).enhance(contrast)
    img = img.filter(ImageFilter.UnsharpMask(2, 70, 2))

    out = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    out.paste((20, 16, 30, 255), (0, 0), rounded(SIZE, 8, 76))
    out.paste(frame + (255,), (0, 0), rounded(SIZE, 18, 66))
    out.paste(img, (0, 0), rounded(SIZE, 26, 58))
    out.save(os.path.join(DST, name + ".png"))
    print(name)


for key, args in ICONS.items():
    build(key, *args)
