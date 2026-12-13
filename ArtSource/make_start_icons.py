"""Level logos of the first two campaign levels in the style of the other LevelIcons (256², rounded frame, gloss):
Level_Tunnel (the light at the end of a tiled road tunnel, a car, an ice puddle) and Level_TrailerPark (two-tone trailer
on grass under a boom barrier). Output: Assets/Sprites/LevelIcons/*.png (CampaignSetup assigns them).
Usage: python ArtSource/make_start_icons.py
"""
from PIL import Image, ImageDraw, ImageFilter

S = 4  # supersampling
W = 256 * S
OUT = "Assets/Sprites/LevelIcons/"


def s(v):
    return int(round(v * S))


def pts(p):
    return [(s(x), s(y)) for x, y in p]


def rect(d, x0, y0, x1, y1, c, r=0):
    d.rounded_rectangle([s(x0), s(y0), s(x1), s(y1)], radius=s(r), fill=c)


def glow(img, box, color, blur):
    layer = Image.new("RGBA", (W, W), color[:3] + (0,))
    ImageDraw.Draw(layer).ellipse([s(v) for v in box], fill=color)
    img.alpha_composite(layer.filter(ImageFilter.GaussianBlur(s(blur))))


def finish(art, border, name):
    """Rounded frame with a coloured border, a shadow below and a gloss over the top."""
    out = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(out)
    rect(d, 2, 6, 254, 255, (12, 12, 16, 200), 38)
    rect(d, 5, 5, 251, 246, (22, 22, 26, 255), 36)
    gloss = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    ImageDraw.Draw(gloss).ellipse([s(-60), s(-120), s(316), s(80)], fill=(255, 255, 255, 34))
    art.alpha_composite(gloss)
    mask = Image.new("L", (W, W), 0)
    ImageDraw.Draw(mask).rounded_rectangle([s(12), s(12), s(244), s(243)], radius=s(30), fill=255)
    out.paste(art, (0, 0), mask)
    d.rounded_rectangle([s(12), s(12), s(244), s(243)], radius=s(30), outline=border, width=s(3))
    out.resize((256, 256), Image.LANCZOS).save(OUT + name)
    print("saved", OUT + name)


def tunnel():
    img = Image.new("RGBA", (W, W), (38, 36, 36, 255))
    d = ImageDraw.Draw(img)
    # One-point perspective: the far end is the rectangle (104..152, 84..122).
    x0, y0, x1, y1 = 104, 84, 152, 122
    d.polygon(pts([(0, 0), (256, 0), (x1, y0), (x0, y0)]), fill=(48, 45, 44, 255))          # ceiling
    d.polygon(pts([(0, 0), (x0, y0), (x0, y1), (0, 256)]), fill=(146, 134, 108, 255))       # walls
    d.polygon(pts([(256, 0), (x1, y0), (x1, y1), (256, 256)]), fill=(118, 108, 88, 255))
    d.polygon(pts([(0, 256), (256, 256), (x1, y1), (x0, y1)]), fill=(52, 52, 55, 255))      # road

    def lerp(a, b, t):
        return a + (b - a) * t

    for side, sx, ex in ((0, 0, x0), (1, 256, x1)):
        for t0, t1, c in ((0.60, 0.72, (206, 94, 28, 255)),):  # orange band: between two heights of the wall
            d.polygon(pts([(sx, lerp(0, 256, t0)), (ex, lerp(y0, y1, t0)), (ex, lerp(y0, y1, t1)), (sx, lerp(0, 256, t1))]), fill=c)
    for a, b in ((0.02, 0.2), (0.34, 0.5), (0.62, 0.74), (0.84, 0.92)):                        # lamps on the ceiling
        for cx in (0.5,):
            def at(t, off):
                half = lerp(128, 24, t)
                return (128 + off * half, lerp(0, y0, t))
            d.polygon(pts([at(a, -0.12), at(a, 0.12), at(b, 0.12), at(b, -0.12)]), fill=(255, 232, 170, 255))
    for a, b in ((0.0, 0.25), (0.42, 0.6), (0.72, 0.84)):                                      # lane marks
        def at(t, off):
            half = lerp(128, 24, t)
            return (128 + off * half, lerp(256, y1, t))
        d.polygon(pts([at(a, -0.04), at(a, 0.04), at(b, 0.04), at(b, -0.04)]), fill=(232, 230, 222, 255))
    d.rectangle([s(x0), s(y0), s(x1), s(y1)], fill=(236, 246, 255, 255))
    glow(img, (84, 62, 172, 146), (214, 234, 255, 170), 14)
    d = ImageDraw.Draw(img)
    rect(d, 106, 82, 150, 121, (250, 253, 255, 255), 3)
    # An abandoned car on the right, seen from behind; ice on the left.
    d.ellipse([s(22), s(176), s(104), s(212)], fill=(178, 214, 232, 255))
    d.ellipse([s(34), s(181), s(70), s(193)], fill=(222, 240, 250, 255))
    rect(d, 158, 168, 226, 208, (150, 34, 32, 255), 7)
    d.polygon(pts([(168, 170), (176, 148), (208, 148), (216, 170)]), fill=(112, 24, 24, 255))
    d.polygon(pts([(174, 168), (180, 152), (204, 152), (210, 168)]), fill=(34, 42, 52, 255))
    rect(d, 162, 178, 174, 187, (255, 92, 60, 255), 2)
    rect(d, 210, 178, 222, 187, (255, 92, 60, 255), 2)
    rect(d, 180, 182, 204, 193, (232, 230, 220, 255), 2)
    for x in (164, 206):
        rect(d, x, 204, x + 14, 216, (18, 18, 20, 255), 3)
    # The player: the green dot of the other logos, running to the light.
    d.ellipse([s(117), s(150), s(139), s(172)], fill=(24, 60, 36, 255))
    d.ellipse([s(119), s(152), s(137), s(170)], fill=(80, 200, 110, 255))
    finish(img, (255, 190, 84, 255), "Level_Tunnel.png")


def trailer():
    img = Image.new("RGBA", (W, W), (74, 148, 62, 255))
    d = ImageDraw.Draw(img)
    for i in range(0, 256, 32):
        rect(d, 0, i, 256, i + 16, (68, 138, 57, 255))
    d.ellipse([s(20), s(150), s(236), s(222)], fill=(146, 124, 94, 255))      # gravel pad
    d.ellipse([s(40), s(176), s(212), s(204)], fill=(96, 80, 60, 255))        # shadow
    # Trailer: cream top, turquoise bottom, the camera side.
    rect(d, 48, 78, 194, 180, (34, 34, 36, 255), 30)
    rect(d, 51, 81, 191, 177, (238, 228, 198, 255), 27)
    low = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    ld = ImageDraw.Draw(low)
    rect(ld, 51, 81, 191, 177, (62, 150, 146, 255), 27)
    ld.rectangle([0, 0, W, s(134)], fill=(0, 0, 0, 0))
    img.alpha_composite(low)
    d = ImageDraw.Draw(img)
    rect(d, 51, 131, 191, 136, (232, 236, 238, 255))
    for x0, x1 in ((64, 100),):
        rect(d, x0 - 3, 97, x1 + 3, 124, (206, 210, 214, 255), 4)
        rect(d, x0, 100, x1, 121, (44, 56, 70, 255), 2)
        d.polygon(pts([(x0 + 4, 121), (x0 + 14, 100), (x0 + 21, 100), (x0 + 11, 121)]), fill=(92, 112, 130, 255))
    for i in range(6):                                                        # awning
        rect(d, 58 + i * 8, 89, 66 + i * 8, 99, (216, 62, 56, 255) if i % 2 == 0 else (245, 245, 240, 255), 1)
    rect(d, 142, 94, 174, 172, (206, 210, 214, 255), 4)                       # door
    rect(d, 145, 97, 171, 172, (132, 78, 44, 255), 3)
    d.ellipse([s(149), s(104), s(167), s(122)], fill=(206, 210, 214, 255))
    d.ellipse([s(152), s(107), s(164), s(119)], fill=(44, 56, 70, 255))
    d.ellipse([s(102), s(156), s(138), s(192)], fill=(22, 22, 24, 255))       # wheel
    d.ellipse([s(112), s(166), s(128), s(182)], fill=(200, 204, 208, 255))
    d.line(pts([(191, 172), (222, 180)]), fill=(34, 34, 36, 255), width=s(5))
    rect(d, 198, 146, 211, 176, (240, 240, 238, 255), 6)
    # The boom barrier across the bottom.
    rect(d, 24, 194, 42, 238, (70, 72, 78, 255), 3)
    for i in range(8):
        a = 34 + i * 26
        d.polygon(pts([(a, 202), (a + 26, 202), (a + 26, 215), (a, 215)]), fill=(214, 46, 40, 255) if i % 2 == 0 else (245, 245, 242, 255))
    d.line(pts([(34, 216), (242, 216)]), fill=(40, 40, 44, 255), width=s(2))
    finish(img, (110, 226, 214, 255), "Level_TrailerPark.png")


if __name__ == "__main__":
    tunnel()
    trailer()
