"""Turns the UCP soldier's textures into a zombie's: sick green skin, big yellow eyes, filthy bloodied uniform, torn
seams with broken stitches on the sleeves and trousers.

    python ArtSource/make_zombie_soldier_texture.py

Source: Assets/Model/SoldierUCP/ucp_soldier_helmet_vest_tpose.glb (mesh + embedded maps).
Output: Assets/Model/ZombieSoldierUCP/ZombieSoldierUCP_BaseColor.jpg, _Normal.png.
Everything is painted in model space: each texel gets the 3D point it covers, so nothing breaks at UV seams.
Model frame: x = forward, y = the side (T-pose arms along it), z = up; the figure is 1 unit tall, z -0.5..0.5.
"""
import io
import json
import struct
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
GLB = ROOT / "Assets/Model/SoldierUCP/ucp_soldier_helmet_vest_tpose.glb"
OUT = ROOT / "Assets/Model/ZombieSoldierUCP"
N = 2048
PAD = 6  # texels painted past the UV islands (mip bleeding)

# Torn seams: limb, side (sign of y), start..end along the limb (z for legs, |y| for arms), angle round the limb at
# both ends in degrees (legs: 0 outer, 90 front; arms: 0 top, 90 front; 180 / -90 = the other way), half width.
RIPS = [
    ("leg", 1, -0.275, -0.185, 80, 55, 0.0150),   # knee
    ("leg", 1, -0.130, -0.055, 120, 95, 0.0085),
    ("leg", 1, -0.385, -0.300, 20, 35, 0.0110),   # shin, outer seam
    ("leg", 1, -0.300, -0.120, -80, -95, 0.0110),  # back seam
    ("leg", -1, -0.185, -0.075, 75, 100, 0.0135),  # thigh
    ("leg", -1, -0.385, -0.275, 95, 70, 0.0120),  # shin
    ("leg", -1, -0.255, -0.215, 110, 60, 0.0100),
    ("leg", -1, -0.360, -0.200, -60, -85, 0.0120),
    ("arm", 1, 0.145, 0.245, 5, 30, 0.0100),
    ("arm", 1, 0.250, 0.318, 75, 50, 0.0095),
    ("arm", 1, 0.180, 0.300, -70, -50, 0.0090),
    ("arm", -1, 0.215, 0.318, 10, 25, 0.0110),
    ("arm", -1, 0.135, 0.200, 60, 40, 0.0085),
    ("arm", -1, 0.150, 0.270, -55, -75, 0.0090),
]
EYES = [(-0.0188, 0.4150), (0.0172, 0.4150)]  # y, z
EYE_R = 0.0098


def load():
    b = GLB.read_bytes()
    n = struct.unpack("<I", b[12:16])[0]
    j = json.loads(b[20:20 + n])
    base = 20 + n + 8

    def view(i):
        v = j["bufferViews"][i]
        o = base + v.get("byteOffset", 0)
        return b[o:o + v["byteLength"]]

    def acc(i):
        a = j["accessors"][i]
        w = {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[a["type"]]
        return np.frombuffer(view(a["bufferView"]), np.uint32 if a["componentType"] == 5125 else np.float32,
                             a["count"] * w).reshape(a["count"], w)

    p = j["meshes"][0]["primitives"][0]
    pos, nrm = acc(p["attributes"]["POSITION"]), acc(p["attributes"]["NORMAL"])
    zup = lambda v: np.stack([v[:, 0], -v[:, 2], v[:, 1]], 1)
    img = lambda t: np.asarray(Image.open(io.BytesIO(view(j["images"][j["textures"][t]["source"]]["bufferView"])))
                               .convert("RGB"), np.float32) / 255
    mat = j["materials"][0]
    return (zup(pos), zup(nrm), acc(p["attributes"]["TEXCOORD_0"]), acc(p["indices"]).reshape(-1, 3),
            img(mat["pbrMetallicRoughness"]["baseColorTexture"]["index"]), img(mat["normalTexture"]["index"]))


def bake(pos, nrm, uv, tri):
    """Per-texel model position + normal (float32, N x N x 6) and the mask of covered texels, grown by PAD."""
    buf = np.zeros((N, N, 6), np.float32)
    cov = np.zeros((N, N), bool)
    data = np.hstack([pos, nrm])
    for t in tri:
        q = uv[t] * N - 0.5
        x0, y0 = np.maximum(np.floor(q.min(0)).astype(int), 0)
        x1, y1 = np.minimum(np.ceil(q.max(0)).astype(int), N - 1)
        if x1 < x0 or y1 < y0:
            continue
        (ax, ay), (bx, by), (cx, cy) = q
        det = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(det) < 1e-9:
            continue
        X, Y = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        u = ((by - cy) * (X - cx) + (cx - bx) * (Y - cy)) / det
        v = ((cy - ay) * (X - cx) + (ax - cx) * (Y - cy)) / det
        w = np.stack([u, v, 1 - u - v], -1)
        m = (w > -0.02).all(-1)
        buf[Y[m], X[m]] = w[m] @ data[t]
        cov[Y[m], X[m]] = True
    for _ in range(PAD):
        for ax, d in ((0, 1), (0, -1), (1, 1), (1, -1)):
            rc, rb = np.roll(cov, d, ax), np.roll(buf, d, ax)
            new = rc & ~cov
            buf[new] = rb[new]
            cov |= new
    return buf, cov


def vnoise(p, seed):
    """Trilinear value noise 0..1 at points p (n x 3)."""
    i = np.floor(p).astype(np.int64)
    f = (p - i).astype(np.float32)
    f = f * f * (3 - 2 * f)
    out = np.zeros(len(p), np.float32)
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                h = ((i[:, 0] + dx) * 73856093) ^ ((i[:, 1] + dy) * 19349663) ^ ((i[:, 2] + dz) * 83492791) ^ (seed * 2654435)
                h = (h ^ (h >> 13)) * 1274126177 & 0x7FFFFFFF
                h = (h ^ (h >> 16)) & 0xFFFF
                out += (h / 65535.0).astype(np.float32) * (f[:, 0] if dx else 1 - f[:, 0]) * \
                    (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
    return out


def fbm(p, freq, seed, octaves=4):
    s = a = 0
    for o in range(octaves):
        s = s + vnoise(p * freq * 2 ** o, seed + o) * 0.5 ** o
        a += 0.5 ** o
    return s / a


def smooth(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def mix(c, target, a):
    return c + (np.asarray(target, np.float32) - c) * a[:, None]


def limb_axis(t, a, b, sel, lo, hi, bins=48):
    """Centre (a, b) and mean radius of the limb's cross-section along t."""
    k = np.clip(((t - lo) / (hi - lo) * bins).astype(int), 0, bins - 1)
    mid = (np.arange(bins) + 0.5) / bins * (hi - lo) + lo
    ca, cb, r = [], [], []
    for i in range(bins):
        s = sel & (k == i)
        # middle of the extents, not the texel mean: texel density differs between islands
        ca.append((np.percentile(a[s], 2) + np.percentile(a[s], 98)) / 2)
        cb.append((np.percentile(b[s], 2) + np.percentile(b[s], 98)) / 2)
        r.append(np.hypot(a[s] - ca[-1], b[s] - cb[-1]).mean())
    ker = np.ones(7) / 7
    sm = lambda v: np.convolve(np.pad(v, 3, mode="edge"), ker, "valid")
    return tuple(np.interp(t, mid, sm(np.array(v))).astype(np.float32) for v in (ca, cb, r))


def main():
    pos, nrm, uv, tri, col, nmap = load()
    buf, cov = bake(pos, nrm, uv, tri)
    P, nx = buf[cov][:, :3], buf[cov][:, 3]
    x, y, z = P.T
    src = col[cov]
    c = src.copy()
    lum = src @ np.array([0.3, 0.59, 0.11], np.float32)
    grain = fbm(P, 220, 90, 2)

    # --- what is what
    head = smooth(0.30, 0.325, z) * (np.abs(y) < 0.075)
    warm = smooth(0.035, 0.09, src[:, 0] - src[:, 2])
    skin = head * warm * smooth(0.04, 0.10, lum)
    boots = smooth(-0.385, -0.40, z) * warm

    # --- cloth: yellowed, darkened, grimy
    dirty = c * np.array([0.80, 0.75, 0.60], np.float32)
    n1, n2 = fbm(P, 9, 1), fbm(P, 30, 11)
    low = smooth(-0.05, -0.42, z)                     # trousers get dirtier towards the ground
    hands = smooth(0.24, 0.34, np.abs(y)) * (z > 0.1)
    dirt = smooth(0.46, 0.66, n1 * 0.6 + n2 * 0.4 + 0.12 * low + 0.07 * hands) * 0.72
    knees = np.exp(-((z + 0.235) / 0.035) ** 2) * smooth(0, 0.04, x) * smooth(0.35, 0.6, n2)
    dirt = np.maximum(dirt, knees * 0.6)
    dirty = mix(dirty, [0.17, 0.125, 0.07], dirt * (0.8 + 0.4 * grain).clip(0, 1))
    grease = smooth(0.58, 0.70, fbm(P, 14, 31))       # dark greasy patches
    dirty = mix(dirty, [0.06, 0.055, 0.04], grease * 0.55)
    c = dirty
    c = mix(c, [0.13, 0.095, 0.055], boots * smooth(0.35, 0.65, n2) * 0.7)  # mud on the boots

    # --- skin: pale sick green with blotches and dark veins
    tone = np.clip(lum ** 1.35 * 1.35, 0, 1)[:, None] * np.array([0.66, 0.76, 0.48], np.float32)
    blot = smooth(0.45, 0.65, fbm(P, 45, 41))
    tone = mix(tone, [0.21, 0.25, 0.14], blot * 0.45)
    vein = 1 - smooth(0.0, 0.035, np.abs(fbm(P, 55, 51, 3) - 0.5))
    tone = mix(tone, [0.16, 0.20, 0.17], vein * 0.5)
    c = c * (1 - skin[:, None]) + tone * skin[:, None]

    # --- blood: splashes on the chest, sleeves and thighs, dripping
    stretch = P * np.array([1, 1, 0.45], np.float32)   # runs downwards
    b = fbm(stretch, 26, 61) * 0.65 + fbm(P, 90, 71, 3) * 0.35
    where = np.exp(-((z - 0.22) / 0.11) ** 2 - ((y - 0.03) / 0.07) ** 2) * smooth(0, 0.03, x)
    where = np.maximum(where, 0.75 * np.exp(-((np.abs(y) - 0.28) / 0.07) ** 2) * (z > 0.15))
    where = np.maximum(where, 0.65 * np.exp(-((z + 0.13) / 0.09) ** 2))
    blood = smooth(0.60, 0.66, b + 0.10 * where) * np.clip(where * 1.6, 0, 1)
    # mouth: bloody lips and chin
    face = (x > 0.02) * head * (nx > 0)
    rag = fbm(P, 130, 81, 3) - 0.5
    mouth = np.hypot((y + 0.0008) / 0.0175, (z - 0.3795) / 0.0062) + rag * 1.5
    drip = np.abs(y + 0.0008) / 0.016 + smooth(0.379, 0.340, z) * 0.5 + (fbm(stretch * [1, 1, 0.4], 150, 85, 2) - 0.5) * 2.6
    blood = np.maximum(blood, (1 - smooth(0.6, 1.1, mouth)) * face)
    blood = np.maximum(blood, (1 - smooth(0.45, 0.7, drip)) * face * (z < 0.379) * 0.8)
    c = mix(c, [0.24, 0.022, 0.015], blood * 0.88 * (0.75 + 0.5 * grain).clip(0, 1))

    # the mouth itself: a dark gap between the lips with a row of teeth
    ly = (y + 0.0008) / 0.0135
    lip = (z - 0.3795 - 0.0012 * ly ** 2) / 0.0030
    gap = face * (1 - smooth(0.75, 1.0, np.hypot(ly, lip)))
    tooth = gap * (np.abs(((y + 0.0008) / 0.0030) % 1 - 0.5) < 0.36) * (lip > -0.1)
    c = mix(c, [0.05, 0.012, 0.01], gap)
    c = mix(c, [0.50, 0.44, 0.24], tooth * 0.9)

    flat = np.zeros(len(P), np.float32)                # where the normal map goes flat

    # --- torn seams
    arm_sel = (z > 0.13) & (z < 0.36)
    for side in (1, -1):
        for kind in ("leg", "arm"):
            if kind == "leg":
                t, a, bb = z, y * side, x
                sel = (y * side > 0) & (z < -0.03) & (z > -0.41)
                lo, hi = -0.41, -0.03
            else:
                t, a, bb = np.abs(y), z, x
                sel = (y * side > 0.12) & (y * side < 0.33) & arm_sel
                lo, hi = 0.12, 0.33
            ca, cb, r = limb_axis(t, a, bb, sel, lo, hi)
            ang = np.degrees(np.arctan2(bb - cb, a - ca))
            for k, (kd, sd, t0, t1, a0, a1, hw) in enumerate(RIPS):
                if kd != kind or sd != side:
                    continue
                u = (t - t0) / (t1 - t0)
                near = sel & (u > -0.06) & (u < 1.06)
                i = np.nonzero(near)[0]
                uu, tt = u[i], t[i]
                bend = 12 * np.sin(uu * 7 + k)          # the seam isn't a ruler line
                s = (ang[i] - (a0 + (a1 - a0) * uu + bend) + 180) % 360 - 180
                s = np.radians(s) * r[i]
                q = np.stack([tt, np.sign(s) * 0.3, np.zeros_like(tt)], 1)
                jag = fbm(q, 90, 100 + k, 3)            # each lip has its own raggedness
                w = hw * np.clip(np.sin(np.pi * np.clip(uu, 0, 1)), 0, 1) ** 0.55 * (0.35 + 1.2 * jag)
                d = w - np.abs(s)                       # > 0 inside the hole
                cc, ss = c[i], grain[i]
                # worn cloth round the tear, dirty and bloody, then bleached frayed lip
                cc = mix(cc, [0.10, 0.05, 0.035], smooth(-0.016, -0.001, d) * 0.55)
                fray = smooth(-0.0035, -0.0015, d) * (1 - smooth(0.0, 0.0008, d))
                cc = mix(cc, [0.52, 0.50, 0.42], fray * (0.45 + 0.55 * (ss > 0.5)))
                # inside: shadow under the lips, dead green flesh, a raw red gash along the middle of the wide ones
                inside = smooth(0.0, 0.0010, d)
                flesh = mix(np.full((len(i), 3), [0.34, 0.38, 0.23], np.float32) * (0.75 + 0.5 * ss)[:, None],
                            [0.17, 0.18, 0.11], smooth(0.5, 0.7, fbm(P[i], 110, 141, 2)))
                gash = smooth(0.0035, 0.0075, d) * smooth(0.35, 0.55, fbm(P[i], 70, 151, 2))
                flesh = mix(flesh, [0.27, 0.035, 0.025], gash * 0.9)
                flesh = mix(flesh, [0.035, 0.03, 0.02], 1 - smooth(0.0005, 0.0040, d))
                cc = cc * (1 - inside[:, None]) + flesh * inside[:, None]
                # broken stitches: short threads across the seam, hanging a little into the hole, a few still hold
                pitch = 0.0078
                cell = np.floor(tt / pitch)
                off = np.abs(tt / pitch - cell - 0.5 + s * 9) * pitch
                rnd = (np.sin(cell * 91.7 + k * 13 + (s > 0) * 5.3) * 43758.5) % 1   # each half of a stitch on its own
                out = (np.abs(s) < w + 0.0035 + 0.005 * ((rnd * 37) % 1)) & (np.abs(s) > np.where(rnd < 0.16, -1, w - 0.0025))
                thread = (off < 0.0010) & out & (rnd < 0.62) & (uu > -0.05) & (uu < 1.05)
                cc = mix(cc, [0.045, 0.04, 0.035], ((off < 0.0019) & out & (rnd < 0.62)).astype(np.float32) * 0.6)
                cc = mix(cc, [0.47, 0.44, 0.35], thread.astype(np.float32) * 0.9)
                c[i] = cc
                flat[i] = np.maximum(flat[i], inside)

    # --- eyes: big yellow balls in dark sockets, like the other mobs'
    for ey, ez in EYES:
        d = np.hypot(y - ey, (z - ez) * 1.08) / EYE_R
        face = (nx > 0.05) & (x > 0.02) & (z < 0.4275) & (z > 0.39)
        c = mix(c, [0.05, 0.03, 0.025], face * (1 - smooth(1.0, 1.75, d)) * 0.92)
        # the upper lid cuts the ball on a slant, down towards the nose: an angry look
        outer = (y - ey) * np.sign(ey) / EYE_R
        lid = (z - ez) / EYE_R - (0.40 + 0.34 * outer)
        ball = face * (1 - smooth(0.95, 1.03, d)) * (1 - smooth(-0.05, 0.05, lid))
        shade = np.clip(1 - d * d * 0.45, 0, 1)[:, None] * np.array([0.95, 0.74, 0.10], np.float32)
        shade = mix(shade, [0.75, 0.26, 0.02], smooth(0.72, 1.0, d) * 0.7)
        shade = mix(shade, [0.25, 0.08, 0.01], smooth(-0.35, 0.0, lid) * 0.7)
        shade = mix(shade, [0.03, 0.02, 0.01], 1 - smooth(0.24, 0.31, d))
        hl = np.hypot(y - ey - 0.0030, z - ez - 0.0012) / EYE_R
        shade = mix(shade, [1.0, 0.96, 0.75], 1 - smooth(0.10, 0.18, hl))
        c = c * (1 - ball[:, None]) + shade * ball[:, None]
        flat = np.maximum(flat, ball)

    col[cov] = np.clip(c, 0, 1)
    col[~cov] *= np.array([0.6, 0.56, 0.45], np.float32)   # gutters, seen only in far mips
    nm = nmap[cov]
    nmap[cov] = nm + (np.array([0.5, 0.5, 1], np.float32) - nm) * (flat * 0.85)[:, None]
    OUT.mkdir(parents=True, exist_ok=True)
    Image.fromarray((col * 255 + 0.5).astype(np.uint8)).save(OUT / "ZombieSoldierUCP_BaseColor.jpg", quality=92)
    Image.fromarray((nmap * 255 + 0.5).astype(np.uint8)).save(OUT / "ZombieSoldierUCP_Normal.png")
    print("ok", cov.mean())


if __name__ == "__main__":
    main()
