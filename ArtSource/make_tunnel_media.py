"""Pictures and sounds of the road tunnel level (TunnelLevelBuilder):
  Assets/Textures/Tunnel_Signs.png      512² atlas: top half the town sign (2:1), then the board over the tunnel (4:1), then the
                                        clearance plate (4:1);
  Assets/_Sounds/Level/tunnel_collapse.ogg  the way in caving in: a low thump, falling blocks, a tail of gravel (synthesized).

Run from the repo root:  py ArtSource/make_tunnel_media.py   (needs ffmpeg on PATH)
"""
import os
import subprocess

import numpy as np
from PIL import Image, ImageDraw, ImageFont

FONT = "Assets/Fonts/Neon/Manrope-Bold.ttf"
K = 4  # supersampling
RATE = 44100


def text(d, box, s, fill, height):
    """Centred in the box, `height` px tall at most, narrowed to fit its width."""
    x0, y0, x1, y1 = [v * K for v in box]
    size = int(height * K)
    while True:
        font = ImageFont.truetype(FONT, size)
        l, t, r, b = d.textbbox((0, 0), s, font=font)
        if r - l <= x1 - x0:
            break
        size -= 2
    d.text(((x0 + x1 - r - l) / 2, (y0 + y1 - b - t) / 2), s, font=font, fill=fill)


def signs():
    img = Image.new("RGB", (512 * K, 512 * K), (20, 60, 40))
    d = ImageDraw.Draw(img)
    white, green = (232, 236, 228), (22, 92, 58)

    def board(y0, y1, back, line):
        d.rectangle([0, y0 * K, 512 * K, y1 * K], fill=back)
        d.rounded_rectangle([8 * K, (y0 + 8) * K, 504 * K, (y1 - 8) * K], radius=18 * K, outline=line, width=6 * K)

    board(0, 256, green, white)
    text(d, (30, 24, 482, 84), "WELCOME TO", white, 46)
    text(d, (30, 84, 482, 178), "MAPPLEBERRY", white, 84)
    text(d, (30, 184, 482, 236), "POP. 4,180", white, 40)
    board(256, 384, green, white)
    text(d, (30, 270, 482, 336), "MAPPLEBERRY TUNNEL", white, 50)
    text(d, (30, 334, 482, 372), "TURN ON HEADLIGHTS", white, 28)
    board(384, 512, (226, 172, 30), (24, 24, 24))
    text(d, (30, 400, 482, 496), "CLEARANCE 14'-6\"", (24, 24, 24), 62)
    img = img.resize((512, 512), Image.LANCZOS)
    # A little weather: darker toward the bottom edge of each board, faint blotches.
    a = np.asarray(img).astype(np.float32)
    rng = np.random.default_rng(4)
    blot = np.asarray(Image.fromarray((rng.random((24, 24)) * 255).astype(np.uint8)).resize((512, 512), Image.BICUBIC)) / 255.0
    a *= (0.86 + 0.16 * blot)[..., None]
    path = "Assets/Textures/Tunnel_Signs.png"
    Image.fromarray(a.clip(0, 255).astype(np.uint8)).save(path, optimize=True)
    print(path)


def lowpass(a, hz):
    f = np.fft.rfftfreq(len(a), 1 / RATE)
    return np.fft.irfft(np.fft.rfft(a) / (1 + (f / hz) ** 4), len(a))


def collapse():
    rng = np.random.default_rng(11)
    n = int(3.2 * RATE)
    t = np.arange(n) / RATE
    out = np.zeros(n)

    def add(at, clip):
        i = int(at * RATE)
        m = min(len(clip), n - i)
        out[i:i + m] += clip[:m]

    # The big one, then four slabs (TunnelCollapse: one every 0.16 s): a falling sine + a burst of dull noise.
    for k, (at, gain) in enumerate([(0.0, 1.0), (0.16, 0.7), (0.32, 0.8), (0.5, 0.55), (0.72, 0.35)]):
        s = np.arange(int(0.9 * RATE)) / RATE
        thump = np.sin(2 * np.pi * (34 * s + 9 * (1 - np.exp(-s * 18)))) * np.exp(-s * 5.5)
        crack = lowpass(rng.standard_normal(len(s)), 900 - 90 * k) * np.exp(-s * 11) * 2.2
        add(at, (thump * 0.9 + crack) * gain)
    # Blocks knocking against each other, thinning out; gravel running down at the end.
    for at in np.sort(rng.exponential(0.55, 46)):
        if at > 2.4:
            continue
        s = np.arange(int(0.16 * RATE)) / RATE
        f = rng.uniform(140, 620)
        knock = (np.sin(2 * np.pi * f * s) * 0.5 + lowpass(rng.standard_normal(len(s)), 2600)) * np.exp(-s * rng.uniform(28, 60))
        add(at + 0.05, knock * rng.uniform(0.12, 0.4) * np.exp(-at * 0.7))
    gravel = lowpass(rng.standard_normal(n), 4200) - lowpass(rng.standard_normal(n), 500)
    grains = np.repeat(rng.random(n // 300 + 1) ** 5, 300)[:n]
    out += gravel * grains * 0.35 * np.clip(t / 0.25, 0, 1) * np.exp(-np.maximum(0, t - 0.4) * 1.7)
    out += lowpass(rng.standard_normal(n), 70) * 5 * np.exp(-t * 1.8)
    out = np.tanh(out * 1.1)
    out[-int(0.4 * RATE):] *= np.linspace(1, 0, int(0.4 * RATE)) ** 2
    out *= 0.8 / np.abs(out).max()
    path = "Assets/_Sounds/Level/tunnel_collapse.ogg"
    os.makedirs(os.path.dirname(path), exist_ok=True)
    subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-",
                    "-c:a", "libvorbis", "-q:a", "4", path], input=out.astype(np.float32).tobytes(), check=True)
    print(path)


if __name__ == "__main__":
    signs()
    collapse()
