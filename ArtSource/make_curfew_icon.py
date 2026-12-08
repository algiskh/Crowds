"""Level logo for "Комендантский час" (Level_Curfew) in the style of the other LevelIcons (256², rounded dark frame,
top-down map): two wide streets with army sandbag positions and an MRAP, joined by an alley with the red tick nest
in its courtyard, the green player dot. Output: Assets/Sprites/LevelIcons/Level_Curfew.png (CampaignSetup assigns it).
Usage: python ArtSource/make_curfew_icon.py
"""
from PIL import Image, ImageDraw

S = 4  # supersampling
W = 256 * S
OUT = "Assets/Sprites/LevelIcons/Level_Curfew.png"

FRAME = (56, 54, 53, 255)
INNER = (25, 26, 24, 255)
ASPHALT = (44, 45, 47, 255)
WALK = (120, 118, 112, 255)
YELLOW = (226, 186, 52, 255)
WHITE = (230, 230, 225, 255)
BAG = (176, 150, 98, 255)
BAG_DARK = (120, 100, 62, 255)
TAN = (196, 170, 118, 255)
OLIVE = (92, 104, 56, 255)
NEST = (150, 24, 30, 255)
NEST_HI = (214, 70, 72, 255)
SAC = (230, 130, 130, 255)
TICK = (40, 20, 20, 255)
PLAYER = (80, 200, 110, 255)
ZOMBIE = (210, 40, 40, 255)
BLDG = [(82, 34, 25, 255), (60, 66, 70, 255), (112, 84, 56, 255), (74, 82, 60, 255), (96, 60, 44, 255)]


def s(v):
    return int(round(v * S))


def rect(d, x0, y0, x1, y1, c, r=0):
    if r:
        d.rounded_rectangle([s(x0), s(y0), s(x1), s(y1)], radius=s(r), fill=c)
    else:
        d.rectangle([s(x0), s(y0), s(x1), s(y1)], fill=c)


def disc(d, x, y, r, c):
    d.ellipse([s(x - r), s(y - r), s(x + r), s(y + r)], fill=c)


def bags_u(d, x, y, w, h, open_right=True):
    """Sandbag U: front wall + two cheeks, opening to the right (toward the player's side)."""
    t = 5
    rect(d, x, y, x + t, y + h, BAG, 2)
    rect(d, x, y, x + w, y + t, BAG, 2)
    rect(d, x, y + h - t, x + w, y + h, BAG, 2)
    for k in range(3):
        d.line([s(x + 1), s(y + 6 + k * (h - 12) / 2), s(x + t - 1), s(y + 6 + k * (h - 12) / 2)], fill=BAG_DARK, width=S)


def main():
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    rect(d, 4, 4, 252, 252, FRAME, 30)
    rect(d, 14, 14, 242, 242, INNER, 22)

    # Buildings fill the inner square; the streets are cut into them.
    mask = Image.new("L", (W, W), 0)
    ImageDraw.Draw(mask).rounded_rectangle([s(14), s(14), s(242), s(242)], radius=s(22), fill=255)
    layer = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    l = ImageDraw.Draw(layer)
    i = 0
    for y0, y1 in [(14, 52), (204, 242)]:
        for x0 in range(14, 242, 46):
            rect(l, x0 + 2, y0 + 2, min(x0 + 44, 240), y1 - 2, BLDG[i % len(BLDG)])
            i += 1
    for x0, x1 in [(14, 108), (148, 242)]:
        rect(l, x0 + 2, 114, x1 - 2, 142, BLDG[(i + 2) % len(BLDG)])
        i += 1

    # Street A (top) and street B (bottom): wide, sidewalks, centre lines.
    for y0, y1 in [(56, 110), (146, 200)]:
        rect(l, 14, y0, 242, y1, WALK)
        rect(l, 14, y0 + 5, 242, y1 - 5, ASPHALT)
        cy = (y0 + y1) / 2
        rect(l, 14, cy - 2, 242, cy - 0.5, YELLOW)
        rect(l, 14, cy + 0.5, 242, cy + 2, YELLOW)
        for x in range(22, 242, 26):
            rect(l, x, y0 + 15, x + 12, y0 + 16.5, WHITE)
            rect(l, x, y1 - 16.5, x + 12, y1 - 15, WHITE)
    # The alley between them with the courtyard and the nest.
    rect(l, 112, 108, 144, 148, ASPHALT)
    rect(l, 104, 116, 152, 140, (70, 52, 38, 255))
    disc(l, 128, 128, 15, NEST)
    disc(l, 124, 123, 7, NEST_HI)
    for a, b in [(114, 122), (140, 120), (116, 137), (139, 136), (128, 113), (128, 143)]:
        disc(l, a, b, 3.6, SAC)
    for a, b in [(103, 118), (154, 138), (150, 116), (106, 140)]:
        disc(l, a, b, 3, TICK)
        for k in (-1, 1):
            l.line([s(a - 4), s(b + k * 2), s(a + 4), s(b - k * 2)], fill=TICK, width=S)

    # Army positions: sandbag U's and an MRAP in each street.
    bags_u(l, 60, 64, 22, 20)
    bags_u(l, 168, 82, 22, 20)
    bags_u(l, 44, 170, 22, 20)
    bags_u(l, 186, 152, 22, 20)
    rect(l, 120, 64, 152, 80, TAN, 3)
    rect(l, 140, 66, 150, 78, (150, 128, 86, 255), 2)
    disc(l, 130, 72, 4, OLIVE)
    rect(l, 96, 178, 126, 192, OLIVE, 3)
    rect(l, 116, 180, 124, 190, (70, 80, 42, 255), 2)

    # Player behind sandbags in street A, the dead coming.
    disc(l, 72, 74, 7, PLAYER)
    for a, b in [(30, 70), (36, 96), (206, 64), (220, 100), (90, 98)]:
        disc(l, a, b, 4.5, ZOMBIE)

    img.paste(layer, (0, 0), Image.composite(layer, Image.new("RGBA", (W, W)), mask).split()[3])
    img = img.resize((256, 256), Image.LANCZOS)
    img.save(OUT)
    print("saved", OUT)


if __name__ == "__main__":
    main()
