"""Livery of the County Sheriff cruiser (Docs/VehiclesFeature.md > Sheriff cruiser), after Assets/REFs/Vehicles/police1-3.jpg:
door lettering, gold star, roof / trunk markings, 9-1-1 quarter panel, grille and headlights. No real county, no brands.

Writes into Assets/Textures/Vehicles/ (the shared atlas of make_vehicle_details.py is not touched):

  VehicleDetails_Sheriff.png   512x512 RGBA, laid over the detail atlas of the Sheriff palette only, in place of items the
                               cruiser does not use (C10 / F100 fronts, vans' grille, rust, plates a / b)
  VehicleDetails_Sheriff.txt   "<id> x y w h base metallic smoothness" per item; base = palette slot that fills the
                               transparent part (the panel's own paint), so lettering needs no extra material

    python ArtSource/make_sheriff_livery.py
"""
import math
import os
from PIL import Image, ImageDraw, ImageFont

SIZE, SS, PAD = 512, 4, 4
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Textures", "Vehicles")
INK, WHITE = (18, 20, 24, 255), (240, 240, 236, 255)
GOLD, GOLD_DK, GOLD_LT = (214, 164, 48, 255), (128, 88, 18, 255), (246, 212, 110, 255)
GREEN = (24, 74, 48, 255)


def text(d, box, txt, fill, font="arialbd.ttf", spacing=0.0):
    """Text stretched to fill the box exactly (the lettering is condensed / extended like real fleet decals)."""
    x0, y0, x1, y1 = [int(v * SS) for v in box]
    f = ImageFont.truetype(font, 220)
    gap = int(220 * spacing)
    w = sum(f.getbbox(c)[2] - f.getbbox(c)[0] + gap for c in txt) - gap if spacing else 0
    if spacing:
        im = Image.new("L", (w + 60, 320), 0)
        dd, x = ImageDraw.Draw(im), 10
        for c in txt:
            b = f.getbbox(c)
            dd.text((x - b[0], 20), c, fill=255, font=f)
            x += b[2] - b[0] + gap
    else:
        b = f.getbbox(txt)
        im = Image.new("L", (b[2] + 60, 320), 0)
        ImageDraw.Draw(im).text((10, 20), txt, fill=255, font=f)
    im = im.crop(im.getbbox()).resize((x1 - x0, y1 - y0), Image.LANCZOS)
    d._image.paste(Image.new("RGBA", im.size, fill), (x0, y0), im)


def star(d, cx, cy, r, points=6, inner=0.5):
    """Sheriff's star: knobbed points, faceted gold, a dark green ring with the county seal in the middle."""
    cx, cy, r = cx * SS, cy * SS, r * SS

    def outline(k):
        pts = []
        for i in range(points * 2):
            a = math.pi * i / points - math.pi / 2
            q = r * k * (1.0 if i % 2 == 0 else inner)
            pts.append((cx + q * math.cos(a), cy + q * math.sin(a)))
        return pts

    for i in range(points):
        a = 2 * math.pi * i / points - math.pi / 2
        x, y, q = cx + r * 0.9 * math.cos(a), cy + r * 0.9 * math.sin(a), r * 0.12
        d.ellipse((x - q, y - q, x + q, y + q), fill=GOLD_DK)
        d.ellipse((x - q * 0.65, y - q * 0.65, x + q * 0.65, y + q * 0.65), fill=GOLD_LT)
    d.polygon(outline(0.92), fill=GOLD_DK)
    pts = outline(0.84)
    for i in range(len(pts)):
        d.polygon([(cx, cy), pts[i], pts[(i + 1) % len(pts)]], fill=GOLD_LT if i % 2 else GOLD)
    for q, c in ((0.44, GOLD_DK), (0.40, GREEN), (0.27, GOLD_DK), (0.24, GOLD_LT)):
        d.ellipse((cx - r * q, cy - r * q, cx + r * q, cy + r * q), fill=c)


def door(d, w, h):  # COUNTY over SHERIFF, black on the white doors, a gold rule between them
    text(d, (w * 0.27, 3, w * 0.73, h * 0.25), "COUNTY", INK, spacing=0.22)
    d.rectangle([2 * SS, int(h * 0.12) * SS, int(w * 0.23) * SS, int(h * 0.17) * SS], fill=GOLD)
    d.rectangle([int(w * 0.77) * SS, int(h * 0.12) * SS, int(w - 2) * SS, int(h * 0.17) * SS], fill=GOLD)
    text(d, (2, h * 0.34, w - 2, h - 3), "SHERIFF", INK, spacing=0.06)


def badge(d, w, h):
    star(d, w / 2, h / 2, h * 0.485)


def roof(d, w, h):
    text(d, (3, 4, w - 3, h - 4), "SHERIFF", INK, spacing=0.05)


def trunk(d, w, h):
    text(d, (4, 7, w - 4, h - 7), "COUNTY SHERIFF", WHITE, spacing=0.08)


def quarter(d, w, h):  # like the EMERGENCY 9-1-1 block of police1.jpg
    text(d, (4, 3, w - 4, 16), "EMERGENCY", WHITE, spacing=0.05)
    text(d, (4, 21, w - 4, h - 4), "9-1-1", WHITE, spacing=0.05)


def unit(d, w, h):  # fleet number on the front fenders
    text(d, (3, h * 0.3, w - 3, h * 0.72), "27", WHITE)


def grille(d, w, h):  # chrome frame, dark egg-crate, no badge
    d.rounded_rectangle([0, 0, w * SS - 1, h * SS - 1], 8 * SS, fill=(178, 182, 188, 255))
    d.rounded_rectangle([5 * SS, 5 * SS, (w - 5) * SS, (h - 5) * SS], 5 * SS, fill=(10, 10, 12, 255))
    for i in range(1, 12):
        x = (5 + (w - 10) * i / 12) * SS
        d.rectangle([x - SS * 0.7, 6 * SS, x + SS * 0.7, (h - 6) * SS], fill=(84, 88, 94, 255))
    for i in range(1, 6):
        y = (5 + (h - 10) * i / 6) * SS
        d.rectangle([6 * SS, y - SS * 1.0, (w - 6) * SS, y + SS * 1.0], fill=(120, 124, 130, 255))


def head(d, w, h):  # wide wrap headlight, amber corner outboard (u = 1 is the car's outer side)
    d.rounded_rectangle([0, 0, w * SS - 1, h * SS - 1], 6 * SS, fill=(20, 20, 23, 255))
    d.rounded_rectangle([3 * SS, 3 * SS, (w - 3) * SS, (h - 3) * SS], 5 * SS, fill=(206, 208, 206, 255))
    d.rounded_rectangle([7 * SS, 6 * SS, w * 0.70 * SS, (h - 6) * SS], 4 * SS, fill=(238, 239, 232, 255))
    for i in range(1, 7):
        x = (7 + (w * 0.70 - 7) * i / 7) * SS
        d.rectangle([x - SS * 0.5, 7 * SS, x + SS * 0.5, (h - 7) * SS], fill=(204, 207, 206, 255))
    d.rectangle([w * 0.74 * SS, 3 * SS, (w - 4) * SS, (h - 3) * SS], fill=(236, 132, 24, 255))


# id, rect (free blocks of VehicleDetails_Layout.txt), base slot, metallic, smoothness, painter
ITEMS = [
    ("sheriff_door", (4, 108, 338, 98), "Paint2", 0.0, 0.5, door),
    ("sheriff_trunk", (4, 214, 338, 48), "Paint", 0.0, 0.5, trunk),
    ("sheriff_roof", (4, 270, 192, 64), "Paint2", 0.0, 0.5, roof),
    ("sheriff_911", (204, 270, 128, 64), "Paint", 0.0, 0.5, quarter),
    ("sheriff_star", (340, 270, 64, 64), "Paint2", 0.35, 0.6, badge),
    ("sheriff_unit", (412, 270, 56, 64), "Paint", 0.0, 0.5, unit),
    ("sheriff_grille", (236, 4, 144, 60), "Plastic", 0.4, 0.5, grille),
    ("sheriff_head", (388, 4, 108, 42), "Plastic", 0.1, 0.9, head),
]


def main():
    sheet = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    lines = ["# Sheriff livery over the vehicle detail atlas: id x y w h (pixels, top-left origin) base-slot metallic "
             "smoothness. Generated by ArtSource/make_sheriff_livery.py."]
    for name, (x, y, w, h), base, met, smo, paint in ITEMS:
        img = Image.new("RGBA", (w * SS, h * SS), (0, 0, 0, 0))
        d = ImageDraw.Draw(img)
        d._image = img
        paint(d, w, h)
        # Premultiplied downsampling: no dark fringe round the letters.
        pre = Image.new("RGBA", img.size, (0, 0, 0, 0))
        pre.alpha_composite(img)
        small = pre.convert("RGBa").resize((w, h), Image.LANCZOS).convert("RGBA")
        sheet.paste(small, (x, y))
        lines.append(f"{name} {x} {y} {w} {h} {base} {met} {smo}")
    sheet.save(os.path.join(OUT, "VehicleDetails_Sheriff.png"))
    with open(os.path.join(OUT, "VehicleDetails_Sheriff.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    bg = Image.new("RGBA", sheet.size, (150, 150, 150, 255))
    bg.alpha_composite(sheet)
    return bg


if __name__ == "__main__":
    import sys
    preview = main()
    if len(sys.argv) > 1:
        preview.save(sys.argv[1])
