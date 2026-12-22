"""Blood dripping from Hale's table into the pool in «Ночная смена»: three soft, slightly different drops.
    py ArtSource/make_drip_sounds.py  -> Assets/_Sounds/Cutscene/blood_drip_1..3.wav (needs numpy)."""
import wave
from pathlib import Path

import numpy as np

RATE = 44100
folder = Path(__file__).resolve().parent.parent / "Assets/_Sounds/Cutscene"
rng = np.random.default_rng(5)


def smooth(x, n):
    return np.convolve(x, np.hanning(n) / np.hanning(n).sum(), "same")


# A drop into a shallow, thick puddle: a dull tap, then the bubble it closes over - a short tone whose pitch slides up - and a little of the room.
for number, (low, high, bubble) in enumerate(((520, 830, 0.034), (455, 700, 0.042), (590, 980, 0.029)), 1):
    t = np.arange(int(0.4 * RATE)) / RATE
    tap = smooth(rng.standard_normal(len(t)), 28) * np.exp(-t * 420) * 2.2
    s = np.maximum(0, t - bubble)
    pitch = low + (high - low) * (1 - np.exp(-s * 38))
    tone = np.sin(2 * np.pi * np.cumsum(pitch) / RATE) * np.exp(-s * 46) * np.minimum(1, s / 0.004)
    drop = tap + tone * 0.8
    room = np.zeros_like(drop)
    for delay, gain in ((0.019, 0.2), (0.031, 0.14), (0.047, 0.1), (0.073, 0.06)):
        n = int(delay * RATE)
        room[n:] += smooth(drop, 14)[:-n] * gain
    drop = (drop + room) * np.minimum(1, t / 0.0006) * np.minimum(1, (t[-1] - t) / 0.06)
    out = folder / f"blood_drip_{number}.wav"
    with wave.open(str(out), "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes((drop / np.abs(drop).max() * 0.8 * 32767).astype(np.int16).tobytes())
    print(out)
