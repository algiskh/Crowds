"""Recolours the zombie gunner's tan fatigues to sheriff-deputy blue, puts SHERIFF on the back and a star on the chest.

    python ArtSource/make_gunner_texture.py

Source (original tan): ArtSource/Textures/Gunner/soldier_5k_BaseColor_tan.jpg
Output: Assets/Model/Gunner/soldier_5k_BaseColor.jpg (same guid, so material and prefab stay as they are).
Only the warm saturated cloth is touched: grey-green skin, black armour, eyes and mouth are kept.
The badges are projected through the mesh: gunner_uv.npz holds its triangles (bind pose x, y, z, u, v per corner, from
the "Rifle Idle" FBX; z = up, y = the mob's left, x = forward).
"""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "ArtSource/Textures/Gunner/soldier_5k_BaseColor_tan.jpg"
DST = ROOT / "Assets/Model/Gunner/soldier_5k_BaseColor.jpg"

CLOTH = np.array([54, 82, 138]) / 255.0  # uniform colour where the tan cloth had its usual brightness
CLOTH_LUMA = 0.60                        # that usual brightness
CONTRAST = 1.15                          # folds read better on a darker cloth


# Face islands (eyes, sockets, mouth) whose colours pass for cloth: x0, y0, x1, y1 in texels.
KEEP = [(1567, 64, 1672, 140), (1930, 0, 2048, 146), (155, 1940, 366, 2048), (1802, 1982, 2015, 2048),
        (0, 1045, 75, 1125), (0, 583, 160, 785)]


def smooth(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


UV = ROOT / "ArtSource/Textures/Gunner/gunner_uv.npz"
FONT = "C:/Windows/Fonts/impact.ttf"
GOLD = (226, 178, 62)
PX = 4000        # badge drawing resolution, pixels per model unit (the model is 1 unit tall)
SUB = 4          # supersampling per texel


def text_badge(text, width, height):
    """Text stretched to fill width x height model units."""
    font = ImageFont.truetype(FONT, 400)
    x0, y0, x1, y1 = font.getbbox(text)
    img = Image.new("L", (x1 - x0, y1 - y0), 0)
    ImageDraw.Draw(img).text((-x0, -y0), text, fill=255, font=font)
    alpha = np.asarray(img.resize((int(width * PX), int(height * PX)), Image.LANCZOS)) / 255.0
    return np.dstack([np.broadcast_to(np.array(GOLD) / 255.0, alpha.shape + (3,)), alpha])


def star_badge(radius):
    """Six-point sheriff star with balls on the tips, a dark rim and a centre ring."""
    n = int(radius * 2 * PX)
    img = Image.new("RGBA", (n, n), GOLD + (0,))
    d = ImageDraw.Draw(img)
    c = n / 2

    def pt(i, r):
        a = np.pi * i / 6 - np.pi / 2
        return c + np.cos(a) * r * c, c + np.sin(a) * r * c

    def star(outer, inner, ball, fill):
        d.polygon([pt(i, outer if i % 2 == 0 else inner) for i in range(12)], fill=fill)
        for i in range(0, 12, 2):
            x, y = pt(i, 0.84)
            d.ellipse([x - ball * c, y - ball * c, x + ball * c, y + ball * c], fill=fill)

    star(0.98, 0.56, 0.16, (30, 22, 8, 255))
    star(0.86, 0.49, 0.12, GOLD + (255,))
    for r, col in ((0.33, (120, 86, 22, 255)), (0.25, (246, 214, 120, 255))):
        d.ellipse([c - r * c, c - r * c, c + r * c, c + r * c], fill=col)
    return np.asarray(img) / 255.0


def project(out, tris, badge, side, right, up):
    """Paints the badge, centred at lateral `right` / height `up`, seen from side +1 (front) or -1 (back)."""
    size = out.shape[0]
    h, w = badge.shape[:2]
    best = np.full((size, size), np.inf)  # how far outside its triangle a texel is; the closest triangle wins
    offs = (np.arange(SUB) + 0.5) / SUB - 0.5
    src = out.copy()
    for t in tris:
        p, uv = t[:, :3], t[:, 3:]
        n = np.cross(p[1] - p[0], p[2] - p[0])
        if n[0] * side < 0.35 * np.linalg.norm(n):
            continue
        lat, hgt = p[:, 1] * side, p[:, 2]
        if (lat.max() < right - w / PX / 2 or lat.min() > right + w / PX / 2
                or hgt.max() < up - h / PX / 2 or hgt.min() > up + h / PX / 2):
            continue
        x, y = uv[:, 0] * size, (1 - uv[:, 1]) * size
        area = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0])
        if abs(area) < 1e-6:
            continue
        x0, x1 = max(int(x.min()) - 2, 0), min(int(x.max()) + 3, size)
        y0, y1 = max(int(y.min()) - 2, 0), min(int(y.max()) + 3, size)
        gx, gy = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)

        def bary(qx, qy):
            b = ((qx - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (qy - y[0])) / area
            c = ((x[1] - x[0]) * (qy - y[0]) - (qx - x[0]) * (y[1] - y[0])) / area
            return np.stack([1 - b - c, b, c], -1)

        # Distance outside the triangle in texels (2 texels of padding, so seams don't show).
        edges = np.array([np.hypot(x[i - 2] - x[i - 1], y[i - 2] - y[i - 1]) for i in range(3)])
        outside = np.maximum((-bary(gx, gy) * abs(area) / np.maximum(edges, 1e-6)).max(-1), 0)
        take = (outside < 2) & (outside < best[y0:y1, x0:x1])
        acc = np.zeros(gx.shape + (4,))
        for oy in offs:
            for ox in offs:
                k = bary(gx + ox, gy + oy)
                px = ((k @ lat - right) * PX + w / 2).astype(int)
                py = (h / 2 - (k @ hgt - up) * PX).astype(int)
                ok = (px >= 0) & (px < w) & (py >= 0) & (py < h)
                s = badge[np.clip(py, 0, h - 1), np.clip(px, 0, w - 1)]
                a = s[..., 3] * ok
                acc[..., :3] += s[..., :3] * a[..., None]
                acc[..., 3] += a
        a = (acc[..., 3] / SUB ** 2)[..., None]
        col = acc[..., :3] / np.maximum(acc[..., 3:], 1e-6)
        base = src[y0:y1, x0:x1]
        out[y0:y1, x0:x1][take] = (base + (col - base) * a * 0.95)[take]
        best[y0:y1, x0:x1][take] = outside[take]
    return out


def main():
    img = Image.open(SRC).convert("RGB")
    rgb = np.asarray(img) / 255.0
    # Classify on a slightly blurred copy: JPEG colour noise would speckle the mask.
    soft = np.asarray(img.filter(ImageFilter.GaussianBlur(2.5))) / 255.0
    r, g, b = soft[..., 0], soft[..., 1], soft[..., 2]
    top = np.maximum(soft.max(-1), 1e-3)
    sat = (top - soft.min(-1)) / top
    warm = (r >= g) & (g >= b * 0.98)
    mask = smooth(0.23, 0.31, sat) * smooth(0.10, 0.22, top) * warm
    mask *= 1 - smooth(0.62, 0.75, sat)          # glowing eyes, mouth
    for x0, y0, x1, y1 in KEEP:
        mask[y0:y1, x0:x1] = 0
    mask = np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1))) / 255.0

    luma = rgb @ np.array([0.299, 0.587, 0.114])
    blue = CLOTH * (luma / CLOTH_LUMA)[..., None] ** CONTRAST
    out = rgb + (blue - rgb) * mask[..., None]

    tris = np.load(UV)["tris"].astype(float)
    project(out, tris, text_badge("SHERIFF", 0.138, 0.052), side=-1, right=0.0, up=0.245)
    project(out, tris, star_badge(0.036), side=1, right=0.043, up=0.262)
    Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)).save(DST, quality=95, subsampling=0, icc_profile=img.info.get("icc_profile"))


if __name__ == "__main__":
    main()
