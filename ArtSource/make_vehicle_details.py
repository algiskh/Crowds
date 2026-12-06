"""Vehicle detail atlas (Docs/VehiclesFeature.md): headlights, taillights, grilles, markers and licence plates for the
street vehicles, drawn procedurally (no brands). Writes into Assets/Textures/Vehicles/:

  VehicleDetails_Albedo.png    colour (sRGB)
  VehicleDetails_MS.png        metallic in R, smoothness in A (linear)
  VehicleDetails_Emission.png  glow mask of the lamps (the material's Emission map, off until enabled)
  VehicleDetails_Layout.txt    "<id> x y w h" per item, pixels, top-left origin (read by VehicleMeshKit)

The bottom-left 128x128 block is left empty: VehicleBuilder paints each variant's palette swatches there when it
composites Palettes/Veh_<Prefab>_Albedo/_MS.png. Edit the PNGs freely (keep the item rectangles), then run
Tools > Crowds > Build Street Vehicle Models Only. Re-running THIS script overwrites the PNGs (your edits are lost).

    python ArtSource/make_vehicle_details.py
"""
import os
from PIL import Image, ImageDraw, ImageFont

SIZE = 512
PALETTE = 128            # reserved block (bottom-left), 8x8 slots of 16 px
PAD = 4                  # edge-replicated padding around every item (bilinear / mip bleeding)
DENSITY = 220            # px per metre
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


# ------------------------------------------------------------------ shared lamp pieces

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


def head_sedan(L):  # projector headlight with a slanted outer end
    L.polygon([(0, 0.05), (0.82, 0.05), (1, 0.4), (1, 0.95), (0, 0.95)], PLASTIC)
    L.polygon([(0.03, 0.15), (0.8, 0.15), (0.96, 0.43), (0.96, 0.85), (0.03, 0.85)], LENS_EDGE)
    L.circle(0.28, 0.5, 0.3, CHROME_DK)
    L.circle(0.28, 0.5, 0.2, LENS)
    L.circle(0.66, 0.52, 0.26, REFLECT)
    L.circle(0.66, 0.52, 0.14, LENS)


def head_sedan_side(L):
    L.rect((0, 0, 1, 1), PLASTIC, 0.1)
    L.rect((0.05, 0.15, 0.6, 0.85), LENS_EDGE, 0.1)
    L.rect((0.6, 0.15, 0.95, 0.85), AMBER, 0.1)


def grille_sedan(L):
    L.rect((0, 0, 1, 1), MESH_DK, 0.2)
    L.rect((0, 0, 1, 0.22), CHROME, 0.3)
    for i in range(12):
        x = (i + 0.5) / 12
        L.rect((x - 0.006, 0.3, x + 0.006, 0.95), PLASTIC)


def intake_sedan(L):
    L.rect((0, 0, 1, 1), PLASTIC, 0.3)
    L.rect((0.02, 0.15, 0.98, 0.85), MESH_DK, 0.3)
    for i in range(1, 16):
        x = i / 16
        L.rect((x - 0.003, 0.2, x + 0.003, 0.8), PLASTIC)


def tail_sedan(L):
    L.polygon([(0, 0.05), (1, 0.05), (1, 0.95), (0.15, 0.95)], PLASTIC)
    L.polygon([(0.03, 0.12), (0.97, 0.12), (0.97, 0.88), (0.17, 0.88)], RED_DK)
    L.circle(0.7, 0.5, 0.3, RED)
    L.circle(0.45, 0.5, 0.25, RED)
    L.rect((0.14, 0.3, 0.3, 0.7), REVERSE)


def tail_sedan_side(L):
    L.rect((0, 0, 1, 1), PLASTIC, 0.1)
    L.rect((0.05, 0.1, 0.7, 0.9), RED, 0.1)
    L.rect((0.7, 0.1, 0.95, 0.9), AMBER, 0.1)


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


ITEMS = [
    ("front_c10", 1.86, 0.40, front_c10),
    ("front_f100", 1.90, 0.39, front_f100),
    ("grille_icecream", 0.80, 0.42, grille_icecream),
    ("grille_llv", 0.80, 0.32, grille_llv),
    ("intake_sedan", 0.80, 0.08, intake_sedan),
    ("grille_humvee", 0.62, 0.24, grille_humvee),
    ("grille_sedan", 0.48, 0.13, grille_sedan),
    ("head_llv", 0.30, 0.23, head_llv),
    ("head_sedan", 0.30, 0.10, head_sedan),
    ("tail_sedan", 0.30, 0.11, tail_sedan),
    ("head_round_sq", 0.26, 0.26, head_round_sq),
    ("head_round", 0.22, 0.22, head_round),
    ("head_sedan_side", 0.17, 0.10, head_sedan_side),
    ("tail_sedan_side", 0.16, 0.12, tail_sedan_side),
    ("amber_rect", 0.16, 0.07, amber_rect),
    ("tail_humvee", 0.14, 0.18, tail_humvee),
    ("tail_c10", 0.13, 0.42, tail_c10),
    ("tail_llv", 0.13, 0.42, tail_llv),
    ("tail_rect", 0.12, 0.20, tail_rect),
    ("tail_f100", 0.10, 0.24, tail_f100),
    ("marker_amber", 0.12, 0.05, marker(AMBER)),
    ("marker_red", 0.12, 0.05, marker(RED)),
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
    for name, _, _, draw in ITEMS:
        x, y, w, h = rects[name]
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
    with open(os.path.join(OUT, "VehicleDetails_Layout.txt"), "w", encoding="utf-8") as f:
        f.write(f"# Vehicle detail atlas {SIZE}x{SIZE}: id x y w h (pixels, top-left origin). Palette block: bottom-left "
                f"{PALETTE}x{PALETTE}. Generated by ArtSource/make_vehicle_details.py.\n")
        for name, _, _, _ in ITEMS:
            f.write("{} {} {} {} {}\n".format(name, *rects[name]))
    print(f"{len(ITEMS)} items -> {os.path.abspath(OUT)}")


if __name__ == "__main__":
    main()
