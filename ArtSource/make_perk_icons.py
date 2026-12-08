"""White perk icons the packs don't have → Assets/Sprites/Perks (128², white on transparent, tinted by rarity).

Run from the repo root:  py -I ArtSource/make_perk_icons.py
  Flame.png — Passive Aggression (PerkConfigBuilder): a stylised flame with an inner tongue cut out.
  FavoriteGun.png — Favourite Weapon: the Navidtbt white assault rifle (30°) with a heart over its top right.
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


RIFLE = ("Assets/Sprites/External/Navidtbt/Game Weapon Icon Pack/Single Icons/PNG/Rifle/White/128/"
         "Name=Assault rifle 01, Size=128, Rotation=30°.png")


def heart(d, cx, cy, r):
    """Filled heart of half-width ~r centred at (cx, cy) (two circles + a point)."""
    k = r * 0.55
    d.ellipse((cx - r, cy - r * 0.75, cx - r + 2 * k, cy - r * 0.75 + 2 * k), fill=255)
    d.ellipse((cx + r - 2 * k, cy - r * 0.75, cx + r, cy - r * 0.75 + 2 * k), fill=255)
    d.polygon([(cx - r * 0.98, cy - r * 0.3), (cx + r * 0.98, cy - r * 0.3), (cx, cy + r * 0.95)], fill=255)


def favorite_gun():
    s = N * SS
    gun = Image.open(RIFLE).convert("RGBA")
    gun = gun.crop(gun.getchannel("A").getbbox())
    k = s * 0.96 / max(gun.size)
    gun = gun.resize((int(gun.width * k), int(gun.height * k)), Image.LANCZOS)
    alpha = Image.new("L", (s, s), 0)
    alpha.paste(gun.getchannel("A"), (int(s * 0.02), int(s * 0.98) - gun.height))
    # Heart top right with a transparent ring around it so it reads over the gun.
    ring = Image.new("L", (s, s), 0)
    heart(ImageDraw.Draw(ring), s * 0.74, s * 0.27, s * 0.25)
    ring = ring.filter(ImageFilter.MaxFilter(int(SS * 6) | 1))
    alpha = Image.fromarray(np.minimum(np.asarray(alpha), 255 - np.asarray(ring)))
    heart(ImageDraw.Draw(alpha), s * 0.74, s * 0.27, s * 0.2)
    alpha = alpha.filter(ImageFilter.GaussianBlur(SS * 0.3)).resize((N, N), Image.LANCZOS)
    a = np.asarray(alpha)
    rgba = np.dstack([np.full_like(a, 255)] * 3 + [a])
    out = "Assets/Sprites/Perks/FavoriteGun.png"
    Image.fromarray(rgba, "RGBA").save(out)
    print(out)


if __name__ == "__main__":
    main()
    favorite_gun()
