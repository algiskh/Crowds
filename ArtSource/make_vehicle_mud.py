"""Mud for the vehicles (Docs/VehiclesFeature.md > Mud) from ArtSource/Textures/mud_texture*.png.

Writes into Assets/Textures/Vehicles/:

  VehicleMud.png / .txt         512x512 RGBA atlas: single splats cut out of mud_texture.png (a splat = one connected piece of
                                the alpha channel, whatever touches its box but belongs to a neighbour is left out), turned
                                with the long side level, + the splash fan (mud_texture_corner) and the arc (mud_texture3).
                                "<id> x y w h", top-left origin. The source for anything muddy.
  VehicleDetails_Mud.png / .txt livery over the vehicle detail atlas (format: make_sheriff_livery.py): side panels behind the
                                front and the rear arch, painted from the splats over the car's own paint, in place of items
                                that Pickup_Ray and the old pickups don't use. The front of the car is on the right.

    python ArtSource/make_vehicle_mud.py
"""
import math
import os
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "Textures")
OUT = os.path.join(HERE, "..", "Assets", "Textures", "Vehicles")
SIZE, PAD = 512, 4


# ------------------------------------------------------------------ cutting

def load(name):
    return Image.open(os.path.join(SRC, name)).convert("RGBA")


def label(mask):
    """Connected pieces (8 neighbours) by runs and union-find."""
    parent = [0]

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    lab, above = np.zeros(mask.shape, np.int32), []
    for y in range(mask.shape[0]):
        d = np.diff(np.concatenate([[0], mask[y].astype(np.int8), [0]]))
        runs = []
        for s, e in zip(np.nonzero(d == 1)[0], np.nonzero(d == -1)[0]):
            mine = 0
            for ps, pe, pl in above:
                if ps <= e and pe >= s:
                    root = find(pl)
                    if mine:
                        a, b = sorted((root, find(mine)))
                        parent[b] = mine = a
                    else:
                        mine = root
            if not mine:
                mine = len(parent)
                parent.append(mine)
            lab[y, s:e] = mine
            runs.append((s, e, mine))
        above = runs
    return np.array([find(i) for i in range(len(parent))])[lab]


def grow(mask, n):
    for _ in range(n):
        p = np.pad(mask, 1)
        mask = p[1:-1, 1:-1] | p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:]
    return mask


def trim(im, threshold=8):
    a = np.asarray(im.getchannel("A")) > threshold
    ys, xs = np.nonzero(a)
    return im.crop((xs.min(), ys.min(), xs.max() + 1, ys.max() + 1))


def resize(im, w, h):  # premultiplied: no dark fringe
    return im.convert("RGBa").resize((max(1, round(w)), max(1, round(h))), Image.LANCZOS).convert("RGBA")


def rotate(im, degrees):
    return trim(im.convert("RGBa").rotate(degrees, Image.BICUBIC, expand=True).convert("RGBA"))


def cut(points, solid=60):
    """The splats that cover the given points of mud_texture.png; the faint rim round each one is kept, the neighbours aren't."""
    im = load("mud_texture.png")
    px = np.asarray(im).copy()
    lab = label(px[..., 3] > solid)
    out = {}
    for name, (x, y) in points.items():
        mine = lab == lab[y, x]
        assert lab[y, x] and mine.sum() > 1000, name
        keep = grow(mine, 4) & ~grow((lab > 0) & ~mine, 1) | mine
        own = px.copy()
        own[..., 3] = np.where(keep, own[..., 3], 0)
        ys, xs = np.nonzero(mine)
        angle = 0.5 * math.degrees(math.atan2(2 * np.cov(xs, ys)[0, 1], np.var(xs) - np.var(ys)))
        out[name] = rotate(trim(Image.fromarray(own)), angle)
    return out


# id, a point inside the splat (pixels of mud_texture.png), width in the atlas
SPLATS = [("mud_smear", (200, 760), 232), ("mud_puddle", (850, 560), 150), ("mud_streak", (210, 150), 190), ("mud_splat", (830, 320), 160),
          ("mud_fan", (700, 90), 150), ("mud_clots", (70, 500), 120), ("mud_drip", (520, 740), 170), ("mud_blob", (430, 100), 84),
          ("mud_dry", (440, 240), 130), ("mud_lace", (100, 890), 110), ("mud_tail", (940, 500), 66), ("mud_spot", (72, 180), 44), ("mud_chip", (125, 615), 28)]


# ------------------------------------------------------------------ atlas

def atlas(splats):
    items = [("mud_splash", resize(*fit(trim(load("mud_texture_corner.png")), 216))), ("mud_arc", resize(*fit(trim(load("mud_texture3.png")), 200)))]
    items += [(n, resize(*fit(splats[n], w))) for n, _, w in SPLATS]
    items.sort(key=lambda i: -i[1].height)
    sheet, lines = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0)), []
    free = [(PAD, PAD, SIZE - PAD, SIZE - PAD)]  # guillotine: the lowest free box that takes it
    for name, im in items:
        w, h = im.width + PAD, im.height + PAD
        fits = sorted((b for b in free if b[2] - b[0] >= w and b[3] - b[1] >= h), key=lambda b: (min(b[2] - b[0] - w, b[3] - b[1] - h)))
        assert fits, f"{name} {im.size} doesn't fit"
        x0, y0, x1, y1 = box = fits[0]
        free.remove(box)
        if x1 - x0 - w > y1 - y0 - h:
            free += [(x0 + w, y0, x1, y1), (x0, y0 + h, x0 + w, y1)]
        else:
            free += [(x0 + w, y0, x1, y0 + h), (x0, y0 + h, x1, y1)]
        sheet.paste(im, (x0, y0))
        lines.append(f"{name} {x0} {y0} {im.width} {im.height}")
    sheet.save(os.path.join(OUT, "VehicleMud.png"))
    write("VehicleMud.txt", "Mud splats 512x512 (alpha): id x y w h (pixels, top-left origin).", sorted(lines))
    return sheet


def fit(im, w):
    return im, w, im.height * w / im.width


def write(name, head, lines):
    with open(os.path.join(OUT, name), "w", encoding="utf-8", newline="\n") as f:
        f.write(f"# {head} Generated by ArtSource/make_vehicle_mud.py.\n" + "\n".join(lines) + "\n")


# ------------------------------------------------------------------ panels behind the arches

PPM, SS = 76 / 0.476, 4  # 76 px = 0.476 m of the side, from the sill up


class Panel:
    """A piece of the side in metres: z from its rear end (left) forwards, y up from the sill."""

    def __init__(self, width):
        self.w, self.m = round(width * PPM), width
        self.im = Image.new("RGBA", (self.w * SS, 76 * SS), (0, 0, 0, 0))

    def put(self, im, z, y, w, h=None, turn=0.0, flip=False, strength=1.0):
        """A splat with its middle at (z, y), w metres wide."""
        im = im.transpose(Image.FLIP_LEFT_RIGHT) if flip else im
        k = PPM * SS
        im = resize(im, w * k, (h or im.height * w / im.width) * k)
        if turn:
            im = rotate(im, turn)
        if strength < 1:
            im.putalpha(im.getchannel("A").point(lambda a: int(a * strength)))
        layer = Image.new("RGBA", self.im.size, (0, 0, 0, 0))
        layer.paste(im, (round(z * k - im.width / 2), round(self.im.height - y * k - im.height / 2)))
        self.im.alpha_composite(layer)

    def film(self, foot, reach, strength):
        """Dried dirty water: thickest at the foot of the arch, gone before the edge."""
        h, w = self.im.height, self.im.width
        z, y = np.meshgrid((np.arange(w) + 0.5) / (PPM * SS), (h - np.arange(h) - 0.5) / (PPM * SS))
        rng = np.random.default_rng(4)
        cloud = sum(np.asarray(Image.fromarray(rng.random((n, n * 2)).astype(np.float32)).resize((w, h), Image.BICUBIC)) / k for n, k in ((4, 1), (9, 2), (21, 3)))
        cloud = (cloud - cloud.min()) / (cloud.max() - cloud.min())
        far = np.hypot((z - foot) / np.where(z < foot, reach, 0.4), y / 0.42)
        a = np.clip(1.15 - far, 0, 1) * (0.45 + 0.75 * cloud) * strength * np.clip(z / 0.2, 0, 1)
        film = np.dstack([np.full((h, w), c, np.float32) for c in (104, 84, 64)] + [np.clip(a, 0, 1) * 255]).astype(np.uint8)
        self.im.alpha_composite(Image.fromarray(film))

    def rust(self, name, length, height):
        """The car's own rust strip goes on under the mud (VehicleDetails_Rust), from the rear end."""
        x, y, w, h = next([int(v) for v in l.split()[1:5]] for l in open(os.path.join(OUT, "VehicleDetails_Layout.txt")) if l.startswith(name + " "))
        strip = Image.open(os.path.join(OUT, "VehicleDetails_Rust.png")).convert("RGBA").crop((x, y, x + w, y + h))
        self.put(strip, length / 2, height / 2, length, height)

    def done(self):
        """Fades to nothing at the front, rear and top edge (the rust stays: the next strip takes it on)."""
        px = np.asarray(self.im).astype(np.float32).copy()
        h, w = px.shape[:2]
        e = 0.03 * PPM * SS
        keep = np.minimum(np.clip(np.arange(w)[::-1] / e, 0, 1)[None, :], np.clip(np.arange(h) / e, 0, 1)[:, None])
        px[..., 3] *= keep
        return Image.fromarray(px.astype(np.uint8))


def panels(s):
    splash, arc = trim(load("mud_texture_corner.png")), trim(load("mud_texture3.png"))
    front = Panel(0.97)   # foot of the arch 0.665 m from the rear end
    front.rust("rust_edge_b", 0.67, 0.23)
    front.film(0.665, 0.55, 0.85)
    front.put(splash, 0.40, 0.21, 0.62, 0.46, flip=True)
    front.put(arc, 0.80, 0.25, 0.46, 0.46, flip=True)
    front.put(s["mud_splat"], 0.56, 0.07, 0.30, turn=-20)
    front.put(s["mud_smear"], 0.36, 0.035, 0.42, turn=3)
    rear = Panel(0.735)   # foot 0.48 m from the rear end
    rear.film(0.48, 0.5, 0.95)
    rear.put(splash, 0.26, 0.22, 0.50, 0.42, flip=True)
    rear.put(arc, 0.60, 0.25, 0.44, 0.46, flip=True)
    rear.put(s["mud_puddle"], 0.36, 0.10, 0.26, turn=25, flip=True)
    rear.put(s["mud_blob"], 0.14, 0.15, 0.13)
    return front.done(), rear.done()


def main():
    splats = cut({n: p for n, p, _ in SPLATS})
    sheet = atlas(splats)
    front, rear = panels(splats)
    livery, lines = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0)), []

    def put(name, im, x, y, w, h, base):
        livery.paste(resize(im, w, h), (x, y))
        lines.append(f"{name} {x} {y} {w} {h} {base} 0.0 0.12")

    y0, y1 = [round((0.476 - v) * PPM * SS) for v in (0.326, 0.281)]  # the moulding of Pickup_Ray: the same mud on black plastic
    x = 72
    for name, im, at in (("mud_front", front, 4), ("mud_rear", rear, 167)):
        w = im.width // SS
        put(name, im, x, 108, w, 76, "Paint")
        put(name + "_strip", im.crop((0, y0, im.width, y1)), at, 342, w, 12, "Plastic")
        x += w + PAD * 2
    livery.save(os.path.join(OUT, "VehicleDetails_Mud.png"))
    write("VehicleDetails_Mud.txt", "Mud over the vehicle detail atlas: id x y w h base-slot metallic smoothness.", lines)
    return sheet, front, rear


if __name__ == "__main__":
    import sys
    pictures = main()
    if len(sys.argv) > 1:  # a look at it all on paint
        show = Image.new("RGBA", (1200, 1140), (52, 108, 106, 255))
        show.alpha_composite(pictures[0].resize((1024, 1024)).crop((0, 0, 1024, 1024)).resize((800, 800)), (0, 0))
        show.alpha_composite(pictures[1], (0, 820))
        show.alpha_composite(pictures[2], (640, 820))
        show.convert("RGB").save(sys.argv[1])
