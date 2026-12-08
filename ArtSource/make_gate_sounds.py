"""Steel gate open / close one-shots for the town levels (LevelGate on ChainLinkGate) from
ArtSource/Sounds/metalDoorOpen.mp3 → Assets/_Sounds/Gate/gate_steel_open.wav, gate_steel_close.wav.

Run from the repo root:  py -I ArtSource/make_gate_sounds.py   (needs ffmpeg on PATH)

The source (24 kHz stereo, 20.6 s) holds three ~5–6 s takes of a rolling steel gate plus a short knock at the end.
A take is too long for the 2.5 s panel animation, so each clip = the take's start (onset + first rattle) crossfaded
into its end (the stop transient and its ring-out): open from take 2, close from take 3 (a little lower and darker).
"""
import os
import subprocess
import wave
import numpy as np

SRC = "ArtSource/Sounds/metalDoorOpen.mp3"
OUT = "Assets/_Sounds/Gate"
RATE = 24000
XFADE = 0.2  # s

# (name, head start..end, tail start..end) in seconds of the source; tail starts ~0.2 s before the stop transient.
CLIPS = [
    ("gate_steel_open", (7.77, 9.20), (11.70, 13.25), 1.0),
    ("gate_steel_close", (13.30, 14.60), (16.74, 18.25), 0.94),
]


def load():
    raw = subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-i", SRC, "-ac", "1", "-ar", str(RATE),
                          "-f", "s16le", "-"], check=True, capture_output=True).stdout
    return np.frombuffer(raw, np.int16).astype(np.float32) / 32768.0


def cut(a, t0, t1):
    return a[int(t0 * RATE):int(t1 * RATE)].copy()


def resample(a, factor):
    """Plays `factor` × faster (factor < 1 = lower pitch, longer)."""
    n = int(len(a) / factor)
    return np.interp(np.arange(n) * factor, np.arange(len(a)), a).astype(np.float32)


def main():
    a = load()
    os.makedirs(OUT, exist_ok=True)
    for name, head, tail, pitch in CLIPS:
        h, t = cut(a, *head), cut(a, *tail)
        n = int(XFADE * RATE)
        ramp = np.linspace(0.0, 1.0, n, dtype=np.float32)
        mid = h[-n:] * np.sqrt(1.0 - ramp) + t[:n] * np.sqrt(ramp)   # equal-power crossfade
        clip = np.concatenate([h[:-n], mid, t[n:]])
        if pitch != 1.0:
            clip = resample(clip, pitch)
        fade_in, fade_out = int(0.005 * RATE), int(0.25 * RATE)
        clip[:fade_in] *= np.linspace(0, 1, fade_in)
        clip[-fade_out:] *= np.linspace(1, 0, fade_out) ** 2
        clip *= 0.7 / max(1e-6, np.abs(clip).max())                  # peak −3 dBFS
        path = os.path.join(OUT, name + ".wav")
        with wave.open(path, "wb") as w:
            w.setnchannels(1)
            w.setsampwidth(2)
            w.setframerate(RATE)
            w.writeframes((clip * 32767).astype(np.int16).tobytes())
        print(f"{path}: {len(clip) / RATE:.2f} s")


if __name__ == "__main__":
    main()
