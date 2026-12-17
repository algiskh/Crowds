"""Pictures and sounds of the road tunnel level (TunnelLevelBuilder):
  Assets/Textures/Tunnel_Signs.png      512² atlas: top half the town sign (2:1), then the board over the tunnel (4:1), then the
                                        clearance plate (4:1);
  Assets/_Sounds/Level/tunnel_collapse.ogg  the way in caving in: a low thump, falling blocks, a tail of gravel (synthesized).
  Assets/_Sounds/Level/tunnel_scream.ogg    ArtSource/Sounds/tonnel_scream_1.mp3 down a long tiled pipe: before the last horde.
  Assets/_Sounds/Level/car_idle_N.ogg       ArtSource/Sounds/car_engine_sound_N.mp3 as a loop without a seam: cars left running.
  Assets/Textures/Windshield_Cracks.png     ArtSource/Textures/BrokenGlass0045_1_350.jpg with the black made transparent (512x256, the
                                        hole in the middle stays dark): laid over the windscreens (CarCondition builder).

Run from the repo root:  py ArtSource/make_tunnel_media.py   (needs ffmpeg on PATH)
"""
import os
import subprocess

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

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
    text(d, (30, 24, 482, 84), "NOW LEAVING", white, 46)
    text(d, (30, 84, 482, 178), "MAPPLEBERRY", white, 84)
    text(d, (30, 184, 482, 236), "COME BACK SOON", white, 40)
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


def scream():
    """From the dark behind the player: duller than the recording, with the echo of the tunnel."""
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", "ArtSource/Sounds/tonnel_scream_1.mp3", "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"],
                         capture_output=True, check=True).stdout
    x = np.concatenate([np.frombuffer(raw, np.float32).astype(float), np.zeros(int(1.4 * RATE))])
    n = len(x)
    rng = np.random.default_rng(5)
    t = np.arange(int(1.8 * RATE)) / RATE
    room = lowpass(rng.standard_normal(len(t)), 2400) * np.exp(-t * 3.2) * np.clip(t / 0.03, 0, 1)
    size = n + len(room)
    wet = np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(room, size), size)[:n]
    dry = lowpass(x, 3800)
    out = dry / np.abs(dry).max() + 0.75 * wet / np.abs(wet).max()
    out[-int(0.5 * RATE):] *= np.linspace(1, 0, int(0.5 * RATE)) ** 2
    out *= 0.85 / np.abs(out).max()
    path = "Assets/_Sounds/Level/tunnel_scream.ogg"
    subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-",
                    "-c:a", "libvorbis", "-q:a", "4", path], input=out.astype(np.float32).tobytes(), check=True)
    print(path)


def car_idle(n, xfade=0.9):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", f"ArtSource/Sounds/car_engine_sound_{n}.mp3", "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"],
                         capture_output=True, check=True).stdout
    x = np.frombuffer(raw, np.float32).astype(float)[int(0.12 * RATE):-int(0.12 * RATE)]  # mp3 padding
    # The slow swell of the recording would be heard every loop.
    k = int(0.5 * RATE)
    level = np.sqrt(np.convolve(np.pad(x ** 2, k // 2, "reflect"), np.ones(k) / k, "same"))[k // 2:k // 2 + len(x)]
    x = x * (level.mean() / level) ** 0.85
    m = int(xfade * RATE)
    t = np.linspace(0, np.pi / 2, m)
    out = x[:-m].copy()
    out[:m] = x[:m] * np.sin(t) + x[-m:] * np.cos(t)
    out *= 10 ** (-18 / 20) / np.sqrt(np.mean(out ** 2))
    out = np.tanh(out * 1.1) / 1.1
    path = f"Assets/_Sounds/Level/car_idle_{n}.ogg"
    subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-",
                    "-c:a", "libvorbis", "-q:a", "4", path], input=out.astype(np.float32).tobytes(), check=True)
    e = [np.sqrt(np.mean(b ** 2)) for b in np.array_split(out, 8)]
    print(path, f"{len(out) / RATE:.2f} s, level", " ".join(f"{v:.3f}" for v in e), f"seam {abs(out[0] - out[-1]):.4f}")


def cracks():
    a = np.asarray(Image.open("ArtSource/Textures/BrokenGlass0045_1_350.jpg").convert("L").resize((1024, 512), Image.LANCZOS)).astype(np.float32) / 255
    alpha = np.clip((a - 0.1) / 0.6, 0, 1) ** 0.8
    y, x = np.mgrid[0:512, 0:1024]
    # The hole: the dark patch in the middle of the picture (268, 176 of 525x350), a bit milky round it.
    r = np.hypot((x - 523) / 1.5, y - 257)
    milk = np.clip(1 - r / 150, 0, 1) ** 1.5 * 0.4
    hole = (np.hypot((x - 532) / 1.35, y - 257) < 25) & (np.asarray(Image.fromarray((a * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(5))) < 60)
    rgb = np.full((512, 1024, 3), (214, 226, 232), np.float32)
    alpha = np.maximum(alpha, milk)
    rgb[hole] = (8, 9, 11)
    alpha[hole] = 0.95
    img = Image.fromarray(np.dstack([rgb, alpha * 255]).clip(0, 255).astype(np.uint8), "RGBA").resize((512, 256), Image.LANCZOS)
    path = "Assets/Textures/Windshield_Cracks.png"
    img.save(path, optimize=True)
    print(path, "mean alpha", round(float(alpha.mean()), 3))


if __name__ == "__main__":
    signs()
    collapse()
    scream()
    for i in (1, 2):
        car_idle(i)
    cracks()
