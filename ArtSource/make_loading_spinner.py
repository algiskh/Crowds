"""Splits the loading badge (Assets/Resources/UI/LoadingSpinner.png) into two layers of the same size and centre:
LoadingSpinner_Gear.png (turns) and LoadingSpinner_Skull.png (stands still). Used by UI/LoadingScreen.cs.

Run from the repo root:  py -I ArtSource/make_loading_spinner.py   (needs numpy, scipy, pillow)
The skull overlaps the rim, so the rim under it is restored from the same badge turned by whole teeth (45°).
"""
import numpy as np
from PIL import Image
from scipy import ndimage as nd

DIR = "Assets/Resources/UI/"
SIZE = 336          # canvas of both layers, the gear centred on it
OUTLINE = 4         # px of the skull's own black outline
DISC = 88           # radius of the dark middle inside the rim


def turned(img, angle):
    """Rotated copy; alpha premultiplied, or the white under transparent pixels leaks into the edge."""
    p = np.array(img).astype(np.float32)
    p[..., :3] *= p[..., 3:] / 255
    p = np.stack([np.array(Image.fromarray(p[..., i]).rotate(angle, Image.BICUBIC)) for i in range(4)], -1)
    p[..., :3] /= np.maximum(p[..., 3:], 1) / 255
    return p.clip(0, 255)


def main():
    src = Image.open(DIR + "LoadingSpinner.png").convert("RGBA")
    # Centre the gear: its teeth are symmetric, so the alpha box centre is the axis.
    x0, y0, x1, y1 = src.split()[-1].getbbox()
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    src = src.crop((round(cx - SIZE / 2), round(cy - SIZE / 2), round(cx - SIZE / 2) + SIZE, round(cy - SIZE / 2) + SIZE))
    a = np.array(src).astype(np.float32)
    # The badge was cut off a white page: the last pixels of the green edge are white and jagged.
    inside = nd.binary_erosion(a[..., 3] > 250, iterations=3)
    rim = (a[..., 3] > 0) & ~inside
    a[rim, :3] = np.median(a[inside & ~nd.binary_erosion(inside, iterations=3)][:, :3], axis=0)
    a[..., 3] = nd.gaussian_filter(nd.binary_erosion(a[..., 3] > 128, iterations=1).astype(np.float32), 0.9) * 255
    outside = a[..., 3] < 1
    a[outside, :3] = a[rim][0, :3]
    src = Image.fromarray(a.clip(0, 255).astype(np.uint8))
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    yy, xx = np.mgrid[0:SIZE, 0:SIZE]
    rad = np.hypot(xx - SIZE / 2 + 0.5, yy - SIZE / 2 + 0.5)

    bone = (r > 120) & (g > 110) & (r - b > 12) & (r >= g - 4) & (rad < 115)
    bone &= (r + g > 330) | nd.binary_dilation((r + g > 330) & bone, iterations=3)
    labels, n = nd.label(nd.binary_opening(bone, iterations=1))
    # The lit upper part of the rim has the same colour: it is a thin arc at one radius.
    keep = []
    for i in range(1, n + 1):
        part = labels == i
        arc = np.mean((rad[part] > 90) & (rad[part] < 115) & (yy[part] < SIZE / 2 + 40))
        if part.sum() > 60 and arc < 0.5:
            keep.append(i)
    skull = np.isin(labels, keep)
    skull = nd.binary_fill_holes(nd.binary_closing(skull, iterations=7))
    skull = nd.binary_dilation(skull, iterations=OUTLINE)
    soft = np.clip(nd.gaussian_filter(skull.astype(np.float32), 0.8), 0, 1)

    top = a.copy()
    top[..., 3] *= soft
    Image.fromarray(top.clip(0, 255).astype(np.uint8)).save(DIR + "LoadingSpinner_Skull.png")

    # The rim without the skull: holes are taken from turned copies, first the ones where the skull isn't.
    hole = nd.binary_dilation(skull, iterations=2)
    gear = a.copy()
    todo = hole.copy()
    for turn in (90, -90, 45, -45, 135, -135, 180):
        rot = turned(src, turn)
        rot_hole = np.array(Image.fromarray(hole).convert("L").rotate(turn, Image.NEAREST)) > 0
        use = todo & ~rot_hole & (rad > DISC - 2)
        gear[use] = rot[use]
        todo &= ~use
    # The middle is nearly all behind the skull: a plain disc, shaded by the radius like the visible parts of it.
    radii, colors = [], []
    for q in range(60, DISC + 1, 2):
        band = (np.abs(rad - q) < 1.5) & ~hole
        if band.sum() > 30:
            radii.append(q)
            colors.append(np.median(a[band][:, :3], axis=0))
    disc = np.stack([np.interp(rad, radii, [c[i] for c in colors]) for i in range(3)], -1)
    mix = np.clip(DISC - rad, 0, 2)[..., None] / 2
    gear[..., :3] = gear[..., :3] * (1 - mix) + disc * mix
    Image.fromarray(gear.clip(0, 255).astype(np.uint8)).save(DIR + "LoadingSpinner_Gear.png")


if __name__ == "__main__":
    main()
