"""Sounds of "Крыша": the clunk of a block losing its power and the flash behind the mountains.   py ArtSource/make_roof_sounds.py
-> Assets/_Sounds/Cutscene/power_clunk.wav, far_flash.wav (needs numpy)."""
import wave
from pathlib import Path

import numpy as np

RATE = 44100
out = Path(__file__).resolve().parent.parent / "Assets/_Sounds/Cutscene/power_clunk.wav"
rng = np.random.default_rng(7)
t = np.arange(int(1.1 * RATE)) / RATE
thump = np.sin(2 * np.pi * (46 * t + 38 * (1 - np.exp(-t * 28)) / 28)) * np.exp(-t * 9)
noise = np.convolve(rng.standard_normal(len(t)), np.hanning(90) / np.hanning(90).sum(), "same")
relay = noise * (np.exp(-t * 70) + 0.5 * np.exp(-np.abs(t - 0.07) * 120)) * 5
hum = sum(np.sin(2 * np.pi * 120 * k * t) / k for k in (1, 2, 3)) * np.exp(-t * 14) * 0.16
dry = thump + relay + hum
wet = dry.copy()
for delay, gain in ((0.11, 0.3), (0.19, 0.2), (0.31, 0.13)):  # off the hills
    n = int(delay * RATE)
    wet[n:] += dry[:-n] * gain
wet *= np.minimum(1, t / 0.002) * np.minimum(1, (t[-1] - t) / 0.15)
data = (wet / np.abs(wet).max() * 0.85 * 32767).astype(np.int16)
with wave.open(str(out), "wb") as f:
    f.setnchannels(1)
    f.setsampwidth(2)
    f.setframerate(RATE)
    f.writeframes(data.tobytes())
print(out)


# The flash: a low throb with each pulse (times as in RoofCutsceneBuilder.Pulses), then the blow itself rolls in over the hills.
t = np.arange(int(9.5 * RATE)) / RATE
low = lambda n: np.convolve(rng.standard_normal(len(t)), np.hanning(n) / np.hanning(n).sum(), "same")
rumble, air = low(700), low(160)
rumble, air = rumble / rumble.std(), air / air.std()
mix = np.zeros_like(t)
for at, power in ((0.0, 0.3), (0.8, 0.5), (1.7, 0.7), (2.6, 1.3), (3.3, 0.5)):
    s = np.maximum(0, t - at)
    env = np.where(t > at, (1 - np.exp(-s * 14)) * np.exp(-s * 3.2), 0) * power
    mix += env * (0.55 * np.sin(2 * np.pi * (58 - 6 * s) * s) + 0.25 * np.sin(2 * np.pi * 116 * s) + 0.12 * air)
s = np.maximum(0, t - 3.5)
blow = np.where(t > 3.5, (1 - np.exp(-s * 9)) * np.exp(-s * 0.85), 0)
mix += blow * (0.5 * rumble * (0.8 + 0.2 * np.sin(2 * np.pi * 1.7 * s)) + 0.7 * np.sin(2 * np.pi * 33 * s) * np.exp(-s * 1.6))
mix *= np.minimum(1, (t[-1] - t) / 1.2)
out = out.with_name("far_flash.wav")
with wave.open(str(out), "wb") as f:
    f.setnchannels(1)
    f.setsampwidth(2)
    f.setframerate(RATE)
    f.writeframes((np.tanh(mix / np.abs(mix).max() * 1.4) * 0.85 * 32767).astype(np.int16).tobytes())
print(out)
