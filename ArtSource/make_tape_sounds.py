"""Sounds of the tape recorder on the highway (Docs/HighwayLevelFeature.md): Assets/_Sounds/Level/tape_hiss.wav, tape_voice.wav.

Both are synthesized, nothing is recorded: hiss = filtered noise with a slow hum of the motor; voice = a murmur without words
(a buzz through vowel formants, syllable by syllable, with wow and flutter of an old tape). Both loop without a seam.
Usage: py -I ArtSource/make_tape_sounds.py   (numpy)
"""
import os
import wave

import numpy as np

SR = 22050
OUT = "Assets/_Sounds/Level"
rng = np.random.default_rng(11)


def band(x, lo, hi):
    """Circular, so that a loop stays a loop."""
    f = np.fft.rfftfreq(len(x), 1 / SR)
    gain = 1 / (1 + (lo / np.maximum(f, 1)) ** 6) / (1 + (f / hi) ** 6)
    return np.fft.irfft(np.fft.rfft(x) * gain, len(x))


def hiss(seconds):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    x = band(rng.standard_normal(n), 900, 6500)
    return 0.05 * x / x.std() * (1 + 0.15 * np.sin(2 * np.pi * t * 2 / seconds)) + 0.012 * np.sin(2 * np.pi * 50 * t)


VOWELS = [(700, 1150, 2500), (480, 1750, 2450), (320, 2150, 2900), (500, 900, 2400), (340, 750, 2300)]


def voice(seconds):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    at = 0.25
    while at < seconds - 1.2:
        phrase = rng.integers(5, 11)
        for k in range(phrase):
            length = rng.uniform(0.12, 0.23)
            if at + length > seconds - 0.4:
                break
            a, b = int(at * SR), int((at + length) * SR)
            s = t[a:b]
            pitch = 118 * (1.12 - 0.22 * k / phrase) * rng.uniform(0.96, 1.05)
            pitch = pitch * (1 + 0.012 * np.sin(2 * np.pi * 0.9 * s) + 0.005 * np.sin(2 * np.pi * 7.3 * s))
            phase = 2 * np.pi * np.cumsum(pitch) / SR
            formants = VOWELS[rng.integers(len(VOWELS))]
            buzz = np.zeros(b - a)
            for h in range(1, 28):
                f = 118 * h
                gain = sum(g / (1 + ((f - c) / w) ** 2) for c, g, w in zip(formants, (1, 0.6, 0.25), (90, 120, 170)))
                buzz += gain * np.sin(h * phase)
            env = np.sin(np.pi * np.linspace(0, 1, b - a)) ** 0.6
            out[a:b] += buzz * env * rng.uniform(0.7, 1)
            if rng.random() < 0.35:  # a consonant before the vowel
                m = int(0.045 * SR)
                out[a:a + m] += rng.standard_normal(m) * np.hanning(m) * 0.35
            at += length * rng.uniform(0.85, 1.1)
        at += rng.uniform(0.35, 0.8)
    out = band(out, 280, 3300)
    out = np.tanh(out / np.abs(out).max() * 1.8) * 0.55
    return out + hiss(seconds)


def save(name, x):
    os.makedirs(OUT, exist_ok=True)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())
    print(name, f"{len(x) / SR:.1f} s, peak {np.abs(x).max():.2f}, rms {x.std():.3f}")


save("tape_hiss", hiss(4))
save("tape_voice", voice(16))
