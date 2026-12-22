"""Sounds and textures of «Счётчик» (CounterCutsceneBuilder).   py ArtSource/make_counter_media.py
-> Assets/_Sounds/Cutscene/{rv_drive,rv_rain}.ogg loops, marker.wav; Assets/Textures/Cutscene/{glass_*,rain_*}.png and, only if there
is none yet, a stand-in for MappleArena_Sign.png (the prompt of the real picture: Docs/Story/ArenaSignPrompt.md). Needs numpy, Pillow, ffmpeg."""
import subprocess
import wave
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
SOUNDS, PICTURES = ROOT / "Assets/_Sounds/Cutscene", ROOT / "Assets/Textures/Cutscene"
RATE = 44100
rng = np.random.default_rng(41)


def band(n, low, high):
    """Noise of n samples between two frequencies; periodic, so it loops without a seam."""
    f = np.fft.rfftfreq(n, 1 / RATE)
    s = np.fft.rfft(rng.standard_normal(n)) * np.exp(-((np.log(np.maximum(f, 1)) - np.log((low * high) ** 0.5)) / np.log(high / low) * 2) ** 2)
    x = np.fft.irfft(s, n)
    return x / x.std()


def save(name, x, ogg=True):
    data = (x / np.abs(x).max() * 0.85 * 32767).astype(np.int16)
    path = SOUNDS / (name + ".wav")
    with wave.open(str(path), "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(data.tobytes())
    if ogg:
        subprocess.run(["ffmpeg", "-y", "-v", "error", "-i", str(path), "-c:a", "libvorbis", "-q:a", "4", str(path.with_suffix(".ogg"))], check=True)
        path.unlink()


LOOP = 12
t = np.arange(LOOP * RATE) / RATE


def whole(f):  # a frequency with a whole number of periods in the loop
    return round(f * LOOP) / LOOP


engine = sum(a * np.sin(2 * np.pi * whole(f) * t + p) for f, a, p in ((38, 1, 0), (57, 0.5, 1), (76, 0.45, 2), (114, 0.2, 3), (152, 0.12, 4)))
engine *= 1 + 0.12 * np.sin(2 * np.pi * whole(0.5) * t) + 0.08 * np.sin(2 * np.pi * whole(9.5) * t)
road = band(len(t), 60, 420) * 0.5 + band(len(t), 500, 2200) * 0.07
rattle = band(len(t), 1800, 5200) * (np.maximum(0, np.sin(2 * np.pi * whole(0.75) * t + 1)) ** 30) * 0.1
save("rv_drive", engine * 0.55 + road + rattle)

rain = band(len(t), 900, 7000) * 0.45
drops = np.zeros(len(t))
for _ in range(900):  # on the roof of tin
    at, n = rng.integers(0, len(t)), 900
    tick = np.sin(2 * np.pi * rng.uniform(500, 1500) * np.arange(n) / RATE) * np.exp(-np.arange(n) / 130) * rng.uniform(0.2, 1)
    drops[(at + np.arange(n)) % len(t)] += tick
wiper = np.zeros(len(t))
for k in range(int(LOOP / 1.5)):  # a stroke each 1.5 s, as in the picture
    n = int(0.75 * RATE)
    env = np.sin(np.pi * np.arange(n) / n) ** 2
    wiper[(int(k * 1.5 * RATE) + np.arange(n)) % len(t)] += env
save("rv_rain", engine * 0.35 + road * 0.5 + rain + drops * 0.8 + wiper * band(len(t), 250, 900) * 0.35)

n = int(0.42 * RATE)
u = np.arange(n) / RATE
squeak = np.sin(2 * np.pi * np.cumsum(820 + 260 * u / u[-1] + 40 * np.sin(2 * np.pi * 31 * u)) / RATE) * (0.5 + 0.5 * np.sin(2 * np.pi * 47 * u))
rub = np.convolve(rng.standard_normal(n), np.ones(6) / 6, "same")
save("marker", (squeak * 0.35 + rub * 0.8) * np.sin(np.pi * u / u[-1]) ** 0.6, ogg=False)

PICTURES.mkdir(parents=True, exist_ok=True)


def white(alpha, name):
    a = np.clip(alpha * 255, 0, 255).astype(np.uint8)
    Image.merge("RGBA", [Image.new("L", a.shape[::-1], 255)] * 3 + [Image.fromarray(a)]).save(PICTURES / (name + ".png"))


# Drops that sit on the glass: a bright lower rim, nearly empty inside. Tiles.
size = 1024
yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
drops = np.zeros((size, size), np.float32)
for _ in range(900):
    cx, cy, r = rng.uniform(0, size), rng.uniform(0, size), 2 + 9 * rng.random() ** 3
    dx, dy = (xx - cx + size / 2) % size - size / 2, (yy - cy + size / 2) % size - size / 2
    d = np.hypot(dx, dy * 0.85) / r
    drops = np.maximum(drops, np.where(d < 1, 0.1 + 0.75 * d ** 4 * np.clip(0.5 + dy / r * 0.7, 0, 1), 0))
white(drops, "glass_drops")

# Drops that run down: thin broken threads with a head. Tiles.
runs = Image.new("L", (size, size))
draw = ImageDraw.Draw(runs)
for _ in range(34):
    x, y, length = rng.uniform(0, size), rng.uniform(0, size), rng.uniform(80, 320)
    for k in range(int(length)):
        x += rng.normal(0, 0.35)
        w = 0.6 + 2.6 * (k / length) ** 3
        draw.ellipse([x % size - w, (y + k) % size - w, x % size + w, (y + k) % size + w], fill=int(40 + 150 * (k / length) ** 2))
white(np.asarray(runs.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255, "glass_runs")

# Falling rain: slanted streaks. Tiles.
fall = np.zeros((size, size), np.float32)
for _ in range(420):
    x, y, length, a = rng.uniform(0, size), rng.integers(0, size), int(rng.uniform(60, 190)), rng.uniform(0.1, 0.5)
    k = np.arange(length)
    fall[(y + k) % size, (x + k * 0.0).astype(int) % size] += a * np.sin(np.pi * k / length)
white(fall, "rain_fall")

# The sky and the trees mirrored in the windshield: soft dark gaps in a bright veil. Tiles along Y (they run up the glass).
veil = np.ones((size, size), np.float32)
for _ in range(26):
    cy, cx, w, h = rng.uniform(0, size), rng.choice([rng.uniform(0, 330), rng.uniform(700, 1024)]), rng.uniform(90, 230), rng.uniform(30, 90)
    dy = (yy - cy + size / 2) % size - size / 2
    veil *= 1 - 0.85 * np.exp(-((xx - cx) / w) ** 2 - (dy / h) ** 2)
white(veil, "glass_sky")

sign = PICTURES / "MappleArena_Sign.png"
if not sign.exists():
    picture = Image.new("RGB", (1536, 1024), (24, 52, 120))
    draw = ImageDraw.Draw(picture)
    draw.rectangle([24, 24, 1511, 999], outline=(245, 240, 225), width=14)
    draw.rectangle([24, 760, 1511, 999], fill=(178, 34, 40))
    def line(text, y, px, fill):
        font = ImageFont.truetype("C:/Windows/Fonts/ariblk.ttf", px)
        draw.text((768, y), text, font=font, fill=fill, anchor="mm")
    line("WELCOME TO", 190, 100, (255, 255, 255))
    line("MAPPLEARENA", 420, 172, (255, 205, 60))
    line("HOME OF", 830, 60, (255, 255, 255))
    line("MAPPLE APES TEAM", 925, 100, (255, 255, 255))
    picture.save(sign)
print("done")
