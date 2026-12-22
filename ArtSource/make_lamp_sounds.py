"""Sounds of the lamps going out at dawn in «Ночная смена»: the relay of a lamp and a short crackle of sparks.
    py ArtSource/make_lamp_sounds.py  -> Assets/_Sounds/Cutscene/lamp_relay.wav, lamp_sparks.wav (needs numpy)."""
import wave
from pathlib import Path

import numpy as np

RATE = 44100
folder = Path(__file__).resolve().parent.parent / "Assets/_Sounds/Cutscene"
rng = np.random.default_rng(11)


def save(name, data, peak=0.85):
    out = folder / name
    with wave.open(str(out), "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes((data / np.abs(data).max() * peak * 32767).astype(np.int16).tobytes())
    print(out)


def smooth(x, n):
    return np.convolve(x, np.hanning(n) / np.hanning(n).sum(), "same")


# Relay: a dry metallic click with a tiny bounce, the ballast hum of the lamp dying under it. Short, so it sits between the lines.
t = np.arange(int(0.42 * RATE)) / RATE
noise = rng.standard_normal(len(t))
click = (noise - smooth(noise, 12)) * (np.exp(-t * 900) + 0.45 * np.exp(-np.abs(t - 0.012) * 1400) * (t > 0.012))
body = np.sin(2 * np.pi * 1850 * t) * np.exp(-t * 260) * 0.35 + np.sin(2 * np.pi * 620 * t) * np.exp(-t * 120) * 0.25
hum = sum(np.sin(2 * np.pi * 120 * k * t) / k for k in (1, 2, 3, 5)) * np.exp(-t * 11) * 0.09
relay = click + body + hum
relay *= np.minimum(1, t / 0.0008) * np.minimum(1, (t[-1] - t) / 0.05)
save("lamp_relay.wav", relay, 0.8)

# Sparks: a burst of dense pops (most of it in the first 0.2 s) over an electric buzz, then a few late pops.
t = np.arange(int(0.55 * RATE)) / RATE
mix = np.zeros_like(t)
for i in range(70):
    at = rng.exponential(0.07) if i < 60 else rng.uniform(0.15, 0.45)
    if at > t[-1] - 0.02:
        continue
    n = int(at * RATE)
    m = int(rng.uniform(0.002, 0.008) * RATE)
    pop = rng.standard_normal(m) * np.exp(-np.arange(m) / (m / 4))
    mix[n:n + m] += pop * rng.uniform(0.3, 1.0) * (1.0 if i < 60 else 0.4)
mix = mix - smooth(mix, 20) * 0.7  # brittle, not boomy
buzz = np.sign(np.sin(2 * np.pi * 100 * t)) * np.exp(-t * 14) * 0.12 + smooth(rng.standard_normal(len(t)), 6) * np.exp(-t * 18) * 0.5
sparks = mix + buzz
sparks *= np.minimum(1, t / 0.001) * np.minimum(1, (t[-1] - t) / 0.08)
save("lamp_sparks.wav", sparks, 0.8)
