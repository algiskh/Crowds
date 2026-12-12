"""White perk icons the packs don't have → Assets/Sprites/Perks (128², white on transparent, tinted by rarity).

Run from the repo root:  py -I ArtSource/make_perk_icons.py
  Flame.png — Passive Aggression (PerkConfigBuilder): a stylised flame with an inner tongue cut out.
  FavoriteGun.png — Favourite Weapon (after Assets/REFs/Icons/lovely_weapon_logo.png): a 1911-style pistol with a flower
      cut into the grip and a vine on the slide, a bullet dot and a striped heart flying out of the muzzle.
  Armor1.png / Armor2.png — Armour level 1 / 2+ (after plate_carrier.jpg / plate_carrier_full.png): a plate carrier
      with MOLLE slots, then the full set: collar, shoulder pads, groin flap.
  Blast1.png / Blast2.png — Grenade Power level 1 / 2 (after explosion_logo.png): a smoke cloud with spikes on top,
      then a bigger blast with a ring of rays and flying debris.
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SS = 4  # supersampling
N = 128


def main():
    s = N * SS
    img = Image.new("L", (s, s), 0)
    d = ImageDraw.Draw(img)

    def outline(cx, by, h, w, lean, k=64):
        pts = []
        for i in range(k + 1):
            t = i / k
            ang = 2 * np.pi * t
            # Teardrop: x = w·sin(ang)·(1 − cos(ang))/2-ish, y from bottom (0) to tip (h).
            u = (1 - np.cos(ang)) / 2                      # 0 bottom … 1 tip … 0 bottom
            x = w * np.sin(ang) * (1 - u) ** 0.55
            y = h * u ** 1.15
            x += lean * h * u ** 2.2                       # the tip leans
            pts.append((cx + x, by - y))
        return pts

    d.polygon(outline(s * 0.5, s * 0.93, s * 0.86, s * 0.34, 0.18), fill=255)
    d.polygon(outline(s * 0.36, s * 0.86, s * 0.42, s * 0.12, -0.25), fill=255)   # small left tongue
    d.polygon(outline(s * 0.66, s * 0.88, s * 0.5, s * 0.13, 0.3), fill=255)      # small right tongue
    d.polygon(outline(s * 0.5, s * 0.9, s * 0.42, s * 0.15, -0.12), fill=0)       # inner cut-out
    img = img.filter(ImageFilter.GaussianBlur(SS * 0.4)).resize((N, N), Image.LANCZOS)
    a = np.asarray(img)
    rgba = np.dstack([np.full_like(a, 255)] * 3 + [a])
    Image.fromarray(rgba, "RGBA").save("Assets/Sprites/Perks/Flame.png")
    print("Assets/Sprites/Perks/Flame.png")


S = N * SS


def save(alpha, name, blur=0.3):
    """White RGBA from a supersampled alpha mask → Assets/Sprites/Perks/<name>."""
    alpha = alpha.filter(ImageFilter.GaussianBlur(SS * blur)).resize((N, N), Image.LANCZOS)
    a = np.asarray(alpha)
    rgba = np.dstack([np.full_like(a, 255)] * 3 + [a])
    out = f"Assets/Sprites/Perks/{name}"
    Image.fromarray(rgba, "RGBA").save(out)
    print(out)


def P(pts):
    """Points in 0..1 icon space → supersampled pixels."""
    return [(x * S, y * S) for x, y in pts]


def heart(d, cx, cy, r, fill=255):
    """Filled heart of half-width ~r centred at (cx, cy) (two circles + a point)."""
    k = r * 0.55
    d.ellipse((cx - r, cy - r * 0.75, cx - r + 2 * k, cy - r * 0.75 + 2 * k), fill=fill)
    d.ellipse((cx + r - 2 * k, cy - r * 0.75, cx + r, cy - r * 0.75 + 2 * k), fill=fill)
    d.polygon([(cx - r * 0.98, cy - r * 0.3), (cx + r * 0.98, cy - r * 0.3), (cx, cy + r * 0.95)], fill=fill)


def flower(d, cx, cy, r, fill):
    """Five round petals + a hole in the middle."""
    for i in range(5):
        a = np.pi * 2 * i / 5 - np.pi / 2
        px, py = cx + np.cos(a) * r * 0.62, cy + np.sin(a) * r * 0.62
        d.ellipse((px - r * 0.42, py - r * 0.42, px + r * 0.42, py + r * 0.42), fill=fill)
    d.ellipse((cx - r * 0.2, cy - r * 0.2, cx + r * 0.2, cy + r * 0.2), fill=255 - fill)


def favorite_gun():
    img = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(img)
    # 1911 pistol facing right, a bit below the middle (the heart flies up right).
    d.polygon(P([(0.06, 0.40), (0.10, 0.36), (0.70, 0.36), (0.70, 0.49), (0.12, 0.49), (0.06, 0.46)]), fill=255)  # slide
    d.polygon(P([(0.04, 0.37), (0.09, 0.33), (0.11, 0.37)]), fill=255)                                           # hammer
    d.rectangle(P([(0.62, 0.33), (0.66, 0.36)]), fill=255)                                                        # front sight
    d.polygon(P([(0.12, 0.49), (0.60, 0.49), (0.60, 0.55), (0.12, 0.55)]), fill=255)                             # frame
    d.polygon(P([(0.05, 0.47), (0.30, 0.49), (0.21, 0.91), (0.02, 0.89), (0.03, 0.80)]), fill=255)              # grip, raked back
    guard = Image.new("L", (S, S), 0)                                                                             # trigger guard:
    gd = ImageDraw.Draw(guard)                                                                                     # a ring under the frame
    gd.ellipse(P([(0.27, 0.45), (0.50, 0.70)]), fill=255)
    gd.ellipse(P([(0.31, 0.49), (0.46, 0.66)]), fill=0)
    gd.rectangle(P([(0, 0), (1, 0.55)]), fill=0)
    img.paste(255, (0, 0), guard)
    d.line(P([(0.37, 0.55), (0.355, 0.62)]), fill=255, width=int(S * 0.028))                                     # trigger
    # Decoration cut into the gun: a flower on the grip, a vine with leaves along the slide.
    flower(d, S * 0.145, S * 0.70, S * 0.07, 0)
    d.line(P([(0.08, 0.87), (0.125, 0.77)]), fill=0, width=int(S * 0.014))
    vine = [(0.30 + 0.36 * t, 0.425 + 0.025 * np.sin(t * np.pi * 3)) for t in np.linspace(0, 1, 24)]
    d.line(P(vine), fill=0, width=int(S * 0.014), joint="curve")
    for t in (0.2, 0.5, 0.8):
        x, y = 0.30 + 0.36 * t, 0.425 + 0.025 * np.sin(t * np.pi * 3)
        d.ellipse(P([(x - 0.018, y - 0.03), (x + 0.018, y - 0.0)]), fill=0)
    flower(d, S * 0.22, S * 0.425, S * 0.04, 0)
    # Bullet dot and a striped heart flying out of the muzzle.
    d.ellipse(P([(0.73, 0.37), (0.79, 0.43)]), fill=255)
    hx, hy, hr = S * 0.80, S * 0.20, S * 0.17
    heart(d, hx, hy, hr)
    heart(d, hx, hy, hr * 0.72, fill=0)
    stripes = Image.new("L", (S, S), 0)
    sd = ImageDraw.Draw(stripes)
    for i in range(-4, 5):
        x = hx + i * hr * 0.32
        sd.line([(x - hr * 0.25, hy + hr), (x + hr * 0.25, hy - hr)], fill=255, width=int(S * 0.022))
    mask = Image.new("L", (S, S), 0)
    heart(ImageDraw.Draw(mask), hx, hy, hr * 0.72)
    img.paste(255, (0, 0), Image.fromarray(np.minimum(np.asarray(stripes), np.asarray(mask))))
    save(img, "FavoriteGun.png")


def molle(d, x0, x1, y0, y1, rows, cols):
    """Rows of laser-cut MOLLE slots (holes) in a panel."""
    w = (x1 - x0) / cols
    h = (y1 - y0) / rows
    for r in range(rows):
        for c in range(cols):
            d.rectangle(P([(x0 + c * w + w * 0.14, y0 + r * h + h * 0.32), (x0 + (c + 1) * w - w * 0.14, y0 + r * h + h * 0.68)]), fill=0)


def armor(full):
    img = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(img)
    if not full:
        # Plate carrier: two shoulder straps with a neck cut, the front plate, side cummerbund flaps.
        d.polygon(P([(0.25, 0.08), (0.37, 0.06), (0.42, 0.30), (0.30, 0.32)]), fill=255)
        d.polygon(P([(0.75, 0.08), (0.63, 0.06), (0.58, 0.30), (0.70, 0.32)]), fill=255)
        d.rounded_rectangle(P([(0.22, 0.28), (0.78, 0.92)]), radius=S * 0.05, fill=255)
        d.ellipse(P([(0.38, 0.18), (0.62, 0.36)]), fill=0)                                      # neck line
        d.rounded_rectangle(P([(0.13, 0.52), (0.24, 0.86)]), radius=S * 0.02, fill=255)        # cummerbund
        d.rounded_rectangle(P([(0.76, 0.52), (0.87, 0.86)]), radius=S * 0.02, fill=255)
        d.line(P([(0.25, 0.41), (0.75, 0.41)]), fill=0, width=int(S * 0.012))                    # top flap seam
        molle(d, 0.27, 0.73, 0.44, 0.88, 5, 4)
    else:
        # Full set: high collar, shoulder pads, front plate with pouches, side panels, groin flap.
        d.polygon(P([(0.30, 0.10), (0.40, 0.04), (0.60, 0.04), (0.70, 0.10), (0.66, 0.26), (0.34, 0.26)]), fill=255)
        d.polygon(P([(0.40, 0.10), (0.60, 0.10), (0.56, 0.20), (0.44, 0.20)]), fill=0)          # throat opening
        for sx in (1, -1):
            cx = 0.5 + sx * 0.33
            d.polygon(P([(0.5 + sx * 0.18, 0.16), (cx + sx * 0.05, 0.18), (cx + sx * 0.13, 0.34),
                         (cx + sx * 0.10, 0.50), (cx - sx * 0.03, 0.50), (0.5 + sx * 0.20, 0.32)]), fill=255)
            d.line(P([(cx + sx * 0.0, 0.40), (cx + sx * 0.10, 0.37)]), fill=0, width=int(S * 0.014))
        d.rounded_rectangle(P([(0.24, 0.27), (0.76, 0.74)]), radius=S * 0.04, fill=255)
        d.line(P([(0.25, 0.28), (0.75, 0.28)]), fill=0, width=int(S * 0.012))
        for x in (0.40, 0.52):                                                                  # magazine pouch seams
            d.line(P([(x, 0.30), (x, 0.44)]), fill=0, width=int(S * 0.012))
        d.line(P([(0.28, 0.35), (0.72, 0.35)]), fill=0, width=int(S * 0.012))                    # pouch flaps
        d.line(P([(0.28, 0.45), (0.72, 0.45)]), fill=0, width=int(S * 0.012))
        molle(d, 0.27, 0.73, 0.47, 0.72, 3, 4)
        d.rounded_rectangle(P([(0.15, 0.42), (0.25, 0.72)]), radius=S * 0.02, fill=255)
        d.rounded_rectangle(P([(0.75, 0.42), (0.85, 0.72)]), radius=S * 0.02, fill=255)
        d.polygon(P([(0.36, 0.76), (0.64, 0.76), (0.60, 0.90), (0.50, 0.97), (0.40, 0.90)]), fill=255)  # groin
        d.line(P([(0.44, 0.82), (0.56, 0.82)]), fill=0, width=int(S * 0.012))
        d.line(P([(0.46, 0.88), (0.54, 0.88)]), fill=0, width=int(S * 0.012))
    save(img, "Armor2.png" if full else "Armor1.png")


def blast(big):
    img = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(7 if big else 3)
    cy = 0.62 if not big else 0.58
    scale = 0.82 if not big else 1.0
    def puff(x, y, r):
        d.ellipse(P([(0.5 + (x - 0.5) * scale - r * scale, cy + (y - cy) * scale - r * scale),
                     (0.5 + (x - 0.5) * scale + r * scale, cy + (y - cy) * scale + r * scale)]), fill=255)
    # Spiky burst behind the cloud.
    n = 9 if not big else 14
    pts = []
    for i in range(n * 2):
        a = np.pi + np.pi * i / (n * 2 - 1) * 1.0 if not big else 2 * np.pi * i / (n * 2)
        r = (0.40 if i % 2 == 0 else 0.22) * scale * (1.0 if not big else 1.05)
        r *= rng.uniform(0.85, 1.1)
        pts.append((0.5 + np.cos(a) * r, cy - 0.06 + np.sin(a) * r * (1.0 if not big else 0.95)))
    if not big:
        pts = [(0.5 - 0.30 * scale, cy)] + pts + [(0.5 + 0.30 * scale, cy)]
    d.polygon(P(pts), fill=255)
    # Smoke cloud: overlapping puffs with a flat bottom.
    for x, y, r in [(0.25, 0.66, 0.14), (0.40, 0.58, 0.17), (0.58, 0.56, 0.18), (0.75, 0.65, 0.14),
                    (0.33, 0.74, 0.13), (0.52, 0.74, 0.15), (0.68, 0.74, 0.12)]:
        puff(x, y, r)
    d.rectangle(P([(0, 0.5 + 0.38 * scale + (cy - 0.5)), (1, 1)]), fill=0)
    # Inner zigzag flash cut out of the cloud (like the reference).
    zig = [(0.30, 0.70), (0.38, 0.58), (0.44, 0.66), (0.52, 0.52), (0.58, 0.64), (0.66, 0.56), (0.70, 0.68)]
    zig = [(0.5 + (x - 0.5) * scale, cy + (y - cy) * scale) for x, y in zig]
    d.line(P(zig), fill=0, width=int(S * 0.03 * scale), joint="curve")
    if big:
        # Shock ring rays + flying debris around the bigger blast.
        for i in range(12):
            a = 2 * np.pi * i / 12 + 0.13
            r0, r1 = 0.44, 0.49
            d.line(P([(0.5 + np.cos(a) * r0, 0.52 + np.sin(a) * r0 * 0.9),
                      (0.5 + np.cos(a) * r1, 0.52 + np.sin(a) * r1 * 0.9)]), fill=255, width=int(S * 0.02))
        for x, y, r in [(0.08, 0.20, 0.025), (0.90, 0.16, 0.03), (0.94, 0.48, 0.02), (0.05, 0.50, 0.022)]:
            d.polygon(P([(x - r, y), (x, y - r * 1.3), (x + r, y + r * 0.2), (x - r * 0.2, y + r)]), fill=255)
    save(img, "Blast2.png" if big else "Blast1.png")


if __name__ == "__main__":
    main()
    favorite_gun()
    armor(False)
    armor(True)
    blast(False)
    blast(True)
