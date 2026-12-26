"""The burning car of the highway rolls into the wood: the fire flares up, grass and stones under the wheels, a thump against the pine.
Timed for LevelGate._openTime = 2.8 s (it hits the stop at 0.9 of it). py ArtSource/make_wreck_sound.py -> Assets/_Sounds/Level/wreck_roll.wav"""
import os
import wave
import numpy as np

SR, LENGTH, HIT = 44100, 4.6, 2.8 * 0.9
rng = np.random.default_rng(12)
n = int(SR * LENGTH)
t = np.arange(n) / SR


def band(low, high, slope=1.0):
    """Noise between two frequencies, louder in the low end for a bigger slope."""
    spectrum = np.fft.rfft(rng.standard_normal(n))
    f = np.fft.rfftfreq(n, 1 / SR)
    gain = 1 / (1 + (low / np.maximum(f, 1)) ** 4) / (1 + (f / high) ** 4) / np.maximum(f, 20) ** (slope * 0.5)
    x = np.fft.irfft(spectrum * gain, n)
    return x / np.abs(x).max()


def bumps(count, start, end, decay):
    x = np.zeros(n)
    for at in start + (end - start) * np.sqrt(rng.random(count)):  # denser as it gets faster
        i = int(at * SR)
        k = np.arange(min(n - i, int(decay * 6 * SR)))
        x[i:i + len(k)] += rng.uniform(0.3, 1) * np.exp(-k / (decay * SR)) * np.sin(2 * np.pi * rng.uniform(60, 140) * k / SR)
    return x / np.abs(x).max()


speed = np.clip(t / HIT, 0, 1) * (t < HIT)
whoosh = band(90, 900) * np.clip(t / 0.25, 0, 1) * np.exp(-np.clip(t - 0.3, 0, None) / 0.7)
fire = band(200, 2500) * (0.16 + 0.1 * np.sin(2 * np.pi * 3.1 * t) * np.sin(2 * np.pi * 1.3 * t)) * np.clip(t / 0.4, 0, 1)
crackle = np.zeros(n)
for at in rng.random(70) * LENGTH:
    i = int(at * SR)
    k = np.arange(min(n - i, 500))
    crackle[i:i + len(k)] += rng.uniform(0.1, 0.5) * np.exp(-k / 60) * rng.standard_normal(len(k))
roll = band(40, 380) * speed ** 1.2 * 0.8 + band(1200, 6000, 0.3) * speed ** 1.6 * 0.22 + bumps(26, 0.3, HIT, 0.035) * speed * 0.55
after = np.clip(t - HIT, 0, None)
hit = (t >= HIT) * (np.sin(2 * np.pi * (52 * after + 9 * (1 - np.exp(-after / 0.05)))) * np.exp(-after / 0.16)
                    + band(150, 2200) * np.exp(-after / 0.07) * 0.8 + band(1500, 7000, 0.2) * np.exp(-after / 0.35) * 0.18)
creak = np.sin(2 * np.pi * np.cumsum(230 + 60 * np.sin(2 * np.pi * 1.7 * t)) / SR) * np.exp(-((t - 0.45) / 0.22) ** 2) * 0.1
x = whoosh * 0.75 + fire + crackle * 0.35 + roll + hit * 1.1 + creak
x *= np.clip((LENGTH - t) / 0.9, 0, 1)
x = np.tanh(x * 1.3)
x *= 0.89 / np.abs(x).max()
out = os.path.join(os.path.dirname(__file__), "..", "Assets", "_Sounds", "Level", "wreck_roll.wav")
with wave.open(out, "wb") as w:
    w.setnchannels(1)
    w.setsampwidth(2)
    w.setframerate(SR)
    w.writeframes((x * 32767).astype("<i2").tobytes())
print(os.path.normpath(out), f"{LENGTH} s")
