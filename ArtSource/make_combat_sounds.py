"""Boss / death / wreck one-shots from the recordings in ArtSource/Sounds (Docs/SfxClusteringFeature.md ▸ Sources).

Steps: the loud middle footfalls of boss_steps.mp3, each its own clip. The rest: trimmed, faded, brought to one loudness
(RMS of the sounding part, peaks soft-clipped) so random variants don't jump in volume.

Output: Assets/_Sounds/Boss/{boss_step_NN,boss_attack_N,metal_hit,vehicle_explosion}.wav,
        Assets/_Sounds/Deaths/{zombie_dead_N,zombie_dead_fatman_N}.wav
Import settings + references: Tools > Crowds > Content > Setup Combat Sounds (CombatSoundSetup).
Needs ffmpeg on PATH and numpy. Usage: python ArtSource/make_combat_sounds.py
"""
import os
import subprocess
import wave

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "ArtSource", "Sounds")
OUT = os.path.join(ROOT, "Assets", "_Sounds")
SR = 44100

# Starts (s) of the loud middle footfalls; the next one comes ~1.2 s later.
STEPS = [6.17, 7.34, 8.52, 9.82, 10.88, 12.05, 13.23, 14.54]
STEP_LENGTH = 0.62

# output: (source, from s, to s, fade out s, loudness dBFS)
CLIPS = {
    "Boss/boss_attack_1": ("zombie_fatman_boss_attack1.mp3", 0.0, 1.45, 0.25, -12),
    "Boss/boss_attack_2": ("zombie_fatman_boss_attack2.mp3", 0.0, 1.45, 0.15, -12),
    "Boss/metal_hit": ("metal_hit.mp3", 0.085, 1.0, 0.4, -14),
    "Boss/vehicle_explosion": ("exposion_sound.mp3", 0.02, 3.3, 0.8, -12),
    "Deaths/zombie_dead_2": ("zombie_dead.mp3", 0.05, 1.95, 0.3, -19),
    "Deaths/zombie_dead_3": ("zombie_dead1.mp3", 0.0, 1.5, 0.5, -19),
    "Deaths/zombie_dead_4": ("zombie_dead2.mp3", 0.3, 1.75, 0.35, -19),
    "Deaths/zombie_dead_fatman_2": ("zombie_fatman_dead2.mp3", 0.0, 1.75, 0.4, -16),
}


def load(name):
    cmd = ["ffmpeg", "-v", "fatal", "-i", os.path.join(SRC, name), "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"]
    return np.frombuffer(subprocess.run(cmd, capture_output=True).stdout, np.float32).copy()


def save(name, x):
    path = os.path.join(OUT, name + ".wav")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())
    print(f"{name}: {len(x) / SR:.2f} s, peak {20 * np.log10(np.abs(x).max()):.1f} dB, rms {loudness(x):.1f} dB")


def cut(x, start, end, fade_out, fade_in=0.004):
    x = x[int(start * SR): int(end * SR)].copy()
    a, b = int(fade_in * SR), min(int(fade_out * SR), len(x))
    x[:a] *= np.linspace(0, 1, a)
    x[-b:] *= np.linspace(1, 0, b) ** 2
    return x


def loudness(x):
    hop = SR // 50
    p = np.mean(x[: len(x) // hop * hop].reshape(-1, hop) ** 2, axis=1)
    return 10 * np.log10(np.mean(p[p > p.max() * 0.01]) + 1e-12)  # the sounding part only


def to_loudness(x, target):
    y = x * 10 ** ((target - loudness(x)) / 20)
    knee = 0.7  # above it the peaks bend toward 0.97
    over = np.abs(y) > knee
    y[over] = np.sign(y[over]) * (knee + (0.97 - knee) * np.tanh((np.abs(y[over]) - knee) / (0.97 - knee)))
    return y


def main():
    steps = load("boss_steps.mp3")
    for i, start in enumerate(STEPS):
        x = cut(steps, start, start + STEP_LENGTH, 0.2, 0.002)
        save(f"Boss/boss_step_{i + 1:02d}", x / np.abs(x).max() * 0.94)
    for name, (source, start, end, fade, level) in CLIPS.items():
        save(name, to_loudness(cut(load(source), start, end, fade), level))


if __name__ == "__main__":
    main()
