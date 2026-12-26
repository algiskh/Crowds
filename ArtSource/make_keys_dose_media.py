"""Sounds and one picture for the cutscenes "Keys" (after the trailer park) and "Dose" (after the ice arena).

py ArtSource/make_keys_dose_media.py  ->  Assets/_Sounds/Cutscene/*.wav, Assets/Textures/Cutscene/key_tag.jpg
"""
import pathlib
import wave

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = pathlib.Path(__file__).resolve().parent.parent
OUT = ROOT / "Assets/_Sounds/Cutscene"
RATE = 44100
rng = np.random.default_rng(48)


def t(seconds):
    return np.arange(int(RATE * seconds)) / RATE


def band(x, low, high):
    """Band-pass by FFT with soft edges."""
    f = np.fft.rfftfreq(len(x), 1 / RATE)
    gain = 1 / (1 + (low / np.maximum(f, 1)) ** 4) / (1 + (f / high) ** 4)
    return np.fft.irfft(np.fft.rfft(x) * gain, len(x))


def noise(seconds, low, high):
    x = band(rng.standard_normal(int(RATE * seconds)), low, high)
    return x / np.abs(x).max()


def add(to, at, what, gain=1.0):
    i = int(at * RATE)
    n = min(len(what), len(to) - i)
    if n > 0:
        to[i:i + n] += what[:n] * gain


def save(name, x, peak=0.8):
    x = x / np.abs(x).max() * peak
    edge = int(RATE * 0.004)
    x[:edge] *= np.linspace(0, 1, edge)
    x[-edge:] *= np.linspace(1, 0, edge)
    with wave.open(str(OUT / f"{name}.wav"), "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes((x * 32767).astype("<i2").tobytes())


def clink(pitch):
    s = t(0.35)
    x = sum(np.sin(2 * np.pi * pitch * k * s + rng.uniform(0, 6)) * np.exp(-s * d) * g
            for k, d, g in ((1, 16, 1), (1.51, 22, 0.7), (2.23, 30, 0.6), (3.07, 45, 0.4)))
    return x * np.minimum(1, s * 2000)


# A bunch of keys comes off a belt and swings.
keys = np.zeros(int(RATE * 1.5))
for at in np.sort(np.concatenate([rng.uniform(0, 0.45, 9), rng.uniform(0.6, 1.1, 6)])):
    add(keys, at, clink(rng.uniform(2600, 5200)), rng.uniform(0.25, 1) * (1 if at < 0.5 else 0.5))
save("keys", keys, 0.7)

# A wooden sign with a cross for a foot is put down on asphalt: two knocks close together.
thud = np.zeros(int(RATE * 0.6))
for at, g in ((0, 1), (0.085, 0.55)):
    s = t(0.4)
    knock = np.sin(2 * np.pi * (150 - 40 * s) * s) * np.exp(-s * 26) + 0.6 * np.sin(2 * np.pi * 410 * s) * np.exp(-s * 48)
    add(thud, at, knock + 0.5 * noise(0.4, 200, 2500) * np.exp(-s * 60), g)
save("sign_down", thud, 0.85)

# Two short farewell beeps of an old camper.
horn = np.zeros(int(RATE * 1.3))
for at, length in ((0.0, 0.16), (0.27, 0.42)):
    s = t(length + 0.08)
    tone = sum(np.sign(np.sin(2 * np.pi * f * s)) * 0.5 + np.sin(2 * np.pi * f * s) for f in (349, 440))
    tone = band(tone, 260, 2600) * np.minimum(1, s * 90) * np.clip((length + 0.08 - s) / 0.08, 0, 1)
    add(horn, at, tone)
    add(horn, at + 0.13, tone, 0.12)  # off the trailers
save("camper_horn", horn, 0.6)

# Cloth is shaken out and settles.
s = t(1.1)
cloth = noise(1.1, 500, 5000) * (np.exp(-((s - 0.16) / 0.07) ** 2) + 0.7 * np.exp(-((s - 0.42) / 0.12) ** 2) + 0.25 * np.exp(-((s - 0.8) / 0.12) ** 2))
save("cloth", cloth, 0.4)

# The case: two latches.
case = np.zeros(int(RATE * 0.7))
for at in (0.02, 0.21):
    s = t(0.12)
    add(case, at, noise(0.12, 900, 6000) * np.exp(-s * 90) + 0.6 * np.sin(2 * np.pi * 1700 * s) * np.exp(-s * 70))
save("case_latch", case, 0.5)

# The needle: a dull tap, the plunger slides.
s = t(1.0)
needle = noise(1.0, 250, 1400) * np.exp(-s * 45) + 0.22 * noise(1.0, 1800, 5200) * np.exp(-((s - 0.5) / 0.22) ** 2)
save("injection", needle, 0.4)

# She breathes in for the first time in a day: a sharp gasp and a shaky way out.
s = t(2.2)
gasp = noise(2.2, 900, 4200) * np.where(s < 0.42, (s / 0.42) ** 1.6, np.exp(-(s - 0.42) * 30))
out = noise(2.2, 350, 2200) * np.exp(-((s - 1.15) / 0.36) ** 2) * (0.75 + 0.25 * np.sin(2 * np.pi * 8 * s))
save("gasp", gasp + 0.55 * out, 0.5)

# A wrapper, a match, a candle blown out.
s = t(0.9)
wrap = np.zeros(len(s))
for at in rng.uniform(0, 0.75, 60):
    n = t(0.02)
    add(wrap, at, noise(0.02, 2500, 9000) * np.exp(-n * 260), rng.uniform(0.2, 1))
save("wrapper", wrap, 0.35)
s = t(1.2)
match = noise(1.2, 1500, 8000) * (np.where(s < 0.12, 0.5, 0) + np.where(s >= 0.12, np.exp(-(s - 0.12) * 5), 0) * np.minimum(1, np.abs(s - 0.12) * 60))
save("match", match, 0.4)
s = t(0.6)
save("blow", noise(0.6, 300, 2600) * np.exp(-((s - 0.2) / 0.11) ** 2), 0.4)

# A morning without people: wind in the grass, a few birds. A loop.
length = 14.0
s = t(length)
wind = noise(length, 120, 900) * (0.6 + 0.4 * np.sin(2 * np.pi * s / length * 2)) * 0.12
birds = np.zeros(len(s))
for base, times in ((3300, (0.9, 1.35, 1.8, 7.6, 8.05)), (4600, (4.1, 4.28, 4.46, 11.2, 11.38)), (2500, (9.7, 10.1))):
    for at in times:
        n = t(0.17)
        chirp = np.sin(2 * np.pi * (base * n + base * 1.6 * n ** 2 - base * 6 * n ** 3)) * np.sin(np.pi * n / 0.17) ** 2
        add(birds, at, chirp, 0.10)
        add(birds, at + 0.21, chirp, 0.025)
x = wind + birds
over = int(RATE * 0.8)  # the end goes over into the beginning
x[:over] = x[:over] * np.linspace(0, 1, over) + x[-over:] * np.linspace(1, 0, over)
save("morning_field", x[:-over], 0.35)

# The tag on Bob's keys. Everything written in this world is in English.
image = Image.new("RGB", (512, 320), (206, 188, 140))
grain = np.asarray(image).astype(float) + rng.normal(0, 7, (320, 512, 1))
image = Image.fromarray(np.clip(grain, 0, 255).astype("uint8")).filter(ImageFilter.GaussianBlur(0.8))
draw = ImageDraw.Draw(image)
draw.rectangle((10, 10, 501, 309), outline=(150, 128, 84), width=5)
font = ImageFont.truetype("C:/Windows/Fonts/segoeprb.ttf", 92)
small = ImageFont.truetype("C:/Windows/Fonts/segoeprb.ttf", 46)
draw.text((256, 62), "CAMPER", font=small, fill=(40, 44, 70), anchor="mm")
draw.text((256, 150), "NOT for", font=font, fill=(160, 24, 20), anchor="mm")
draw.text((256, 246), "RAY!!", font=font, fill=(160, 24, 20), anchor="mm")
draw.line((90, 205, 236, 200), fill=(160, 24, 20), width=8)
image.save(ROOT / "Assets/Textures/Cutscene/key_tag.jpg", quality=92)
print("ok")
