"""The ordered level / cutscene textures (Docs/TextureOrder.html): ArtSource/Textures/Order/* -> Assets/Textures/Order/*.

Run from the repo root:  py -I ArtSource/make_order_textures.py [Name ...]
Missing pictures are skipped, so it can be re-run as new ones arrive. What happens to a picture:
  * grey ones lose their colour, and their brightness is brought to one level (tints are worked out from the mean);
  * seamless ones are checked on both axes and blended only where the seam shows;
  * everything goes down to 256 px (sheets 512), JPG, or PNG with the colour bled under the transparent pixels.
The materials are dressed by Assets/_Scripts/Editor/Levels/OrderSurfaces.cs.
"""
import os
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

SRC, OUT = "ArtSource/Textures/Order", "Assets/Textures/Order"
BIG, SMALL = "Assets/Fonts/Neon/Unbounded-ExtraBold.ttf", "Assets/Fonts/Neon/GolosText-ExtraBold.ttf"

# name: (kind, options). Kinds: s seamless, p whole picture, a alpha sheet. Options: grey, mean (target brightness of a
# grey one), contrast, flat (even out big light and dark areas), axes (which axes must wrap, x / y), gain (colour), size.
SPEC = {
    "Pine_Needles": ("s", dict(grey=True, mean=.62)),    "Grass_Blades": ("s", dict(grey=True, mean=.62, axes="x")),
    "Mountain_Forest": ("s", dict(gain=2.2)), "Pool_Water": ("s", dict(grey=True, mean=.72)),
    "Sludge_Toxic": ("s", {}),
    "Container_Panel": ("s", dict(grey=True, mean=.72, axes="x")), "Steel_Brushed": ("s", dict(grey=True, mean=.82, contrast=.8)),
    "Metal_Painted_Worn": ("s", dict(grey=True, mean=.8)), "Gate_Slats": ("p", dict(grey=True, mean=.66)),
    "Pipe_Paint_Rust": ("s", dict(grey=True, mean=.7)), "CableTray_Perforated": ("s", dict(grey=True, mean=.66)),
    "Grille_Speaker": ("s", dict(grey=True, mean=.55)), "Wrought_Iron": ("s", dict(grey=True, mean=.66)),
    "Control_Panel": ("p", {}), "Pipe_Insulation": ("s", dict(grey=True, mean=.8)),
    "Wall_SandwichPanel": ("s", dict(grey=True, mean=.86)), "Roof_Membrane": ("s", dict(grey=True, mean=.72)),
    # Plain panes (no frames, nothing behind the glass): the frames are geometry.
    "Window_House": ("p", {}), "Window_Lit": ("s", dict(flat=True, mul=(.95, .79, .66))), "Shop_Display": ("p", dict(gain=1.15)),
    "Door_House": ("p", dict(grey=True, mean=.72)), "Shutter_Roll": ("s", dict(grey=True, mean=.74)),
    "Awning_Stripes": ("s", dict(grey=True, mean=.76, axes="x")), "Tunnel_Panel": ("s", dict(grey=True, mean=.7)),
    "Plaster_Ceiling": ("s", dict(grey=True, mean=.78)), "Floor_Checker_Vinyl": ("s", dict(grey=True, mean=.74)),
    "Wood_Planks_Raw": ("s", {}),
    # One seat fills the picture, but the stands are boxes with a picture on every face: only the backrest is used.
    "Stadium_Seat": ("p", dict(grey=True, mean=.74, crop=(.05, .02, .95, .56))),
    "Board_Ads": ("p", {}), "Vending_Front": ("p", {}), "Stage_Deck": ("s", dict(grey=True, mean=.7)),
    "Freezer_Door": ("p", dict(grey=True, mean=.86)), "Freezer_Goods": ("p", {}), "Carton_White": ("p", {}),
    "Belt_Rubber": ("s", dict(grey=True, mean=.55, flat=True)), "Checkout_Counter": ("s", dict(grey=True, mean=.8)),
    "Bag_Plastic": ("p", dict(grey=True, mean=.68)), "Tarp_Hazmat": ("s", dict(grey=True, mean=.8)),
    "Canvas_Army": ("p", dict(gain=1.15)), "Blanket_Plaid": ("s", {}), "Hazard_Worn": ("s", dict(axes="")),
    "RV_WallVinyl": ("s", dict(grey=True, mean=.86)), "RV_SeatFabric": ("s", dict(flat=True)), "Dash_Plastic": ("s", dict(grey=True, mean=.66)),
    "Curtain_Fabric": ("s", dict(grey=True, mean=.82)), "Blinds_Enamel": ("s", dict(grey=True, mean=.82)),
    "Arena_Entrance": ("p", dict(crop=(.075, .195, .925, 1))), "Plant_Facade": ("s", dict(axes="x")), "Town_Roofs": ("s", dict(grey=True, mean=.6)),
    "Wire_Deck": ("a", dict(grey=True, mean=.72)), "Paint_Road": ("a", {}), "Asphalt_Cracks": ("a", {}),
    "Graffiti_Sheet": ("a", dict(size=512)), "Posters_Sheet": ("a", dict(size=512)), "Floor_Stains": ("a", dict(size=512)),
    "Leaves_Litter": ("a", dict(size=512)),
}


def lum(a):
    return a[..., 0] * .299 + a[..., 1] * .587 + a[..., 2] * .114


def soft(a, radius):
    """Wrapped Gaussian blur of one channel."""
    f = [np.fft.fftfreq(n) for n in a.shape]
    k = np.exp(-2 * (np.pi * radius) ** 2 * (f[0][:, None] ** 2 + f[1][None, :] ** 2))
    return np.real(np.fft.ifft2(np.fft.fft2(a) * k))


def seam(a, axis):
    """How much the wrap-around step stands out against the steps next to it (1 = no seam)."""
    g = lum(a) if a.ndim == 3 else a
    g = np.moveaxis(g, axis, 0)
    near = np.mean([np.abs(g[i + 1] - g[i]).mean() for i in (0, 1, 2, -4, -3, -2)])
    return np.abs(g[0] - g[-1]).mean() / (near + 1e-4)


def wrap(a, axis):
    """Blends the two borders into a copy rolled by half, in a narrow band: the middle stays untouched."""
    n = a.shape[axis]
    m = np.clip((np.abs(np.linspace(-1, 1, n)) - .8) / .18, 0, 1)
    m = m * m * (3 - 2 * m)
    shape = [1] * a.ndim
    shape[axis] = n
    m = m.reshape(shape)
    return a * (1 - m) + np.roll(a, n // 2, axis) * m


def level(a, mean, contrast=1.0):
    """Grey picture to the wanted mean; highlights are compressed instead of clipped."""
    g = lum(a)
    g = g.mean() + (g - g.mean()) * contrast
    for _ in range(6):
        g = g * mean / max(g.mean(), 1e-3)
        g = np.where(g > .9, .9 + .1 * np.tanh((g - .9) / .1), g)
    return np.repeat(np.clip(g, 0, 1)[..., None], 3, -1)


def bleed(rgb, alpha):
    """Colour of the opaque pixels spread under the transparent ones: no halo in the mips."""
    col, w = rgb * alpha[..., None], alpha.copy()
    out, seen = rgb.copy(), alpha > .5
    for r in (2, 4, 8, 16, 32, 64):
        bw = soft(w, r)
        bc = np.stack([soft(col[..., c], r) for c in range(3)], -1) / np.maximum(bw, 1e-4)[..., None]
        take = ~seen & (bw > .02)
        out[take] = bc[take]
        seen |= take
    return np.clip(out, 0, 1)


def fit_text(d, box, text, font, fill, pad=.9):
    """Text as large as the box allows, centred."""
    x0, y0, x1, y1 = box
    size = int((y1 - y0) * 1.5)
    while size > 6:
        f = ImageFont.truetype(font, size)
        b = d.textbbox((0, 0), text, font=f)
        if b[2] - b[0] <= (x1 - x0) * pad and b[3] - b[1] <= (y1 - y0) * pad:
            break
        size -= 2
    d.text(((x0 + x1 - b[0] - b[2]) / 2, (y0 + y1 - b[1] - b[3]) / 2), text, font=f, fill=fill)


def board_ads(img):
    """Invented sponsors on the colour blocks; the green and blue halves meet across the wrap."""
    d = ImageDraw.Draw(img)
    s = img.width / 400
    fit_text(d, (66 * s, 156 * s, 334 * s, 242 * s), "FIZZ", BIG, (240, 236, 226), .8)
    return img


def posters(img):
    """The grey bars on the sheets become words."""
    d, s = ImageDraw.Draw(img), img.width / 400
    ink, pale = (52, 40, 36, 255), (238, 226, 200, 255)
    paper = {}
    def bar(box, text, font, fill, back):
        x0, y0, x1, y1 = (v * s for v in box)
        c = img.getpixel((int(x0 - 5 * s), int((y0 + y1) / 2))) if back is None else back
        d.rectangle((x0 - s, y0 - s, x1 + s, y1 + s), fill=tuple(c[:3]) + (255,))
        fit_text(d, (x0, y0, x1, y1), text, font, fill, .98)
    for box, text, font, fill, back in POSTER_BARS:
        bar(box, text, font, ink if fill == 0 else pale, back)
    return img


# Bars on the 400-px preview of the sheet: (box, words, font, 0 dark / 1 pale ink, colour under the words or the paper).
POSTER_BARS = [
    ((53, 21, 173, 41), "LOST DOG", BIG, 0, None), ((56, 151, 171, 163), "ANSWERS TO BUDDY", SMALL, 0, None),
    ((69, 167, 154, 178), "CALL 555-0142", SMALL, 0, None),
    ((227, 162, 339, 171), "EVACUATION ROUTE", SMALL, 0, None), ((233, 175, 315, 184), "FOLLOW THE SIGNS", SMALL, 0, None),
    ((49, 219, 173, 243), "LIVE TONIGHT", BIG, 1, (62, 36, 66)), ((53, 355, 169, 366), "MAPPLBERRY ICE ARENA", SMALL, 1, (40, 24, 46)),
    ((72, 370, 148, 380), "DOORS AT 8 PM", SMALL, 1, (40, 24, 46)),
    ((225, 300, 349, 317), "QUARANTINE", BIG, 0, None), ((225, 324, 349, 335), "DO NOT ENTER", SMALL, 0, None),
    ((233, 341, 336, 352), "COUNTY HEALTH DEPT.", SMALL, 0, None),
]


def vending(img):
    """The machine's front is 1 : 2, the picture is square: a name board on top, the window, the flap with more red around."""
    w = img.width
    part = lambda y0, y1, h: img.crop((0, int(y0 * w), w, int(y1 * w))).resize((w, int(h * w)), Image.LANCZOS)
    out = Image.new("RGB", (w, 2 * w), img.getpixel((int(.05 * w), int(.86 * w))))
    out.paste(part(0, .735, 1.15), (0, int(.36 * w)))
    out.paste(part(.735, 1, .49), (0, int(1.51 * w)))
    d = ImageDraw.Draw(out)
    d.rounded_rectangle((.06 * w, .05 * w, .94 * w, .32 * w), int(.04 * w), fill=(236, 230, 214), outline=(60, 14, 12), width=int(.012 * w))
    fit_text(d, (.08 * w, .07 * w, .92 * w, .30 * w), "FIZZ", BIG, (176, 22, 20), .78)
    return out


def alpha_sheet(name, img, opt):
    a = np.asarray(img.convert("RGBA"), np.float32) / 255
    rgb, alpha = a[..., :3], a[..., 3]
    if name == "Paint_Road":
        # Opaque on purpose: a discard is dear on phones, and the paint lies on asphalt anyway. Worn-off spots = dark grey.
        g = np.clip(lum(rgb), 0, 1)
        g = g / g[alpha > .9].mean() * .86
        g = np.clip(g, 0, 1) * alpha + .27 * (1 - alpha)
        for axis in (0, 1):
            if seam(g, axis) > 1.6:
                g = wrap(g, axis)
        return np.repeat(g[..., None], 3, -1), None
    if name == "Asphalt_Cracks":
        # The slab itself is dropped: only cracks and patches darken whatever asphalt is under the decal.
        g = np.asarray(Image.fromarray((lum(rgb) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(2)), np.float32) / 255
        slab = np.median(g[alpha > .9])
        dark = np.clip((slab * .82 - g) / (slab * .32), 0, 1) * alpha
        n = len(g)
        edge = np.clip(np.minimum(np.arange(n), np.arange(n)[::-1]) / (n * .08), 0, 1)
        return np.clip(rgb * .8, 0, 1), dark * np.minimum(edge[:, None], edge[None, :]) * .9
    if opt.get("grey"):
        g = lum(rgb)
        rgb = np.repeat(np.clip(g / g[alpha > .5].mean() * opt["mean"], 0, 1)[..., None], 3, -1)
    return rgb, alpha


def make(name):
    kind, opt = SPEC[name]
    path = next((p for e in (".jpg", ".png") if os.path.exists(p := f"{SRC}/{name}{e}")), None)
    if path is None:
        return print(f"{name:22} not there yet")
    img, size = Image.open(path), opt.get("size", 256)
    if kind == "a":
        if name == "Posters_Sheet":
            img = posters(img.convert("RGBA"))
        rgb, alpha = alpha_sheet(name, img, opt)
        if alpha is not None:
            rgba = np.dstack([bleed(rgb, alpha), alpha])
            # Colour and alpha are scaled apart: Pillow would weigh the colour by alpha and undo the bleed.
            ch = [Image.fromarray(rgba[..., c].astype(np.float32), "F").resize((size, size), Image.BOX) for c in range(4)]
            out = np.clip(np.dstack([np.asarray(c) for c in ch]), 0, 1)
            Image.fromarray((out * 255).astype(np.uint8), "RGBA").save(f"{OUT}/{name}.png", optimize=True)
            return print(f"{name:22} alpha {alpha.mean():.2f}")
        a, note = rgb, "opaque"
    else:
        img = img.convert("RGB")
        if "crop" in opt:
            w, h = img.size
            l, t, r, b = opt["crop"]
            img = img.crop((int(l * w), int(t * h), int(r * w), int(b * h)))
        if name == "Board_Ads":
            img = board_ads(img)
        if name == "Vending_Front":
            img = vending(img)
        a, note = np.asarray(img, np.float32) / 255, ""
        if opt.get("flat"):
            low = soft(lum(a), len(a) / 12)
            a = np.clip(a * (low.mean() / np.maximum(low, .02))[..., None], 0, 1)
        if opt.get("grey"):
            a = level(a, opt["mean"], opt.get("contrast", 1))
        if "mul" in opt:
            a = a * np.array(opt["mul"], np.float32)
        if "gain" in opt:
            a = 1 - np.exp(-a * opt["gain"]) if opt["gain"] > 2 else np.clip(a * opt["gain"], 0, 1)
        if kind == "s":
            for axis, letter in ((1, "x"), (0, "y")):
                if letter in opt.get("axes", "xy"):
                    was = seam(a, axis)
                    if was > 1.6:
                        a = wrap(a, axis)
                        note += f" {letter}: seam {was:.1f} -> {seam(a, axis):.1f}"
    high = size * 2 if name == "Vending_Front" else size
    out = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).resize((size, high), Image.LANCZOS)
    if opt.get("grey") or name == "Paint_Road":
        out = out.convert("L")
    out.save(f"{OUT}/{name}.jpg", quality=90, optimize=True)
    print(f"{name:22} mean {np.asarray(out, np.float32).mean() / 255:.2f}{note}")


def wall_art():
    """Graffiti + posters side by side: one atlas, one material for the walls of a level (WallArt.cs)."""
    parts = [f"{OUT}/{n}.png" for n in ("Graffiti_Sheet", "Posters_Sheet")]
    if all(map(os.path.exists, parts)):
        paint, posters_ = (np.asarray(Image.open(p).convert("RGBA")).copy() for p in parts)
        # Fresher paint: the dark green and blue were lost on brick.
        paint[..., :3] = (255 * np.clip((paint[..., :3] / 255.) ** .7 * 1.1, 0, 1)).astype(np.uint8)
        Image.fromarray(np.hstack([paint, posters_]), "RGBA").save(f"{OUT}/Wall_Art.png", optimize=True)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for n in sys.argv[1:] or SPEC:
        make(n)
    wall_art()
