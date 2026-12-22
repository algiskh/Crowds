"""Boss / death / wreck one-shots from the recordings in ArtSource/Sounds (Docs/SfxClusteringFeature.md ▸ Sources).

Steps: the loud middle footfalls of boss_steps.mp3, each its own clip. The rest: trimmed, faded, brought to one loudness
(RMS of the sounding part, peaks soft-clipped) so random variants don't jump in volume.

Output: Assets/_Sounds/Boss/{boss_step_NN,boss_attack_N,metal_hit,vehicle_explosion}.wav,
        Assets/_Sounds/Deaths/{zombie_dead_N,zombie_dead_fatman_N,blob_dead_N}.wav,
        Assets/_Sounds/Damage/{toxic_damage_N,body_hit_N}.wav (synthesized), Assets/_Sounds/Guns/mg_shot.wav (ar_shot, lower)
Import settings + references: Tools > Crowds > Content > Setup Combat Sounds (CombatSoundSetup).
Needs ffmpeg on PATH and numpy. Usage: python ArtSource/make_combat_sounds.py [blobs|toxic|hits]   (only blob_dead_N / toxic_damage_N / body_hit_N + mg_shot)
"""
import os
import subprocess
import sys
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

# Loud pieces of blob_sound.mp3: from s, length s, speed at the start and at the end.
BLOBS = [(1.12, 0.6, 0.85, 2.7), (2.09, 0.5, 0.75, 2.5), (2.91, 0.52, 0.8, 3.0)]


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


def blob_deaths():
    """A dying blob: a piece of its own squelch, the pitch shoots up while a low-pass closes over it."""
    squelch = load("blob_sound.mp3")
    for i, (start, length, low, high) in enumerate(BLOBS):
        x = squelch[int(start * SR): int((start + length) * SR)]
        rate, at = [], 0.0
        while at < len(x) - 1:
            rate.append(at)
            at += low + (high - low) * (at / len(x)) ** 1.5
        y = np.interp(rate, np.arange(len(x)), x)
        k = np.linspace(0, 1, len(y))
        cutoff = 3200 * (450 / 3200) ** k
        a = 1 - np.exp(-2 * np.pi * cutoff / SR)
        for _ in range(3):  # 18 dB/octave
            state = 0.0
            for n in range(len(y)):
                state += a[n] * (y[n] - state)
                y[n] = state
        save(f"Deaths/blob_dead_{i + 1}", to_loudness(cut(y, 0, len(y) / SR, 0.12), -17))


def toxic_damage():
    """Poison eating the skin: a short acid sizzle with crackles and a few small bubbles."""
    for i in range(3):
        rng = np.random.default_rng(40 + i)
        n = int((0.5 + 0.06 * i) * SR)
        t = np.arange(n) / SR
        spectrum = np.fft.rfft(rng.standard_normal(n))
        f = np.fft.rfftfreq(n, 1 / SR)
        centre = 3300 + 500 * i
        hiss = np.fft.irfft(spectrum * np.exp(-0.5 * (np.log2(np.maximum(f, 1) / centre) / 0.65) ** 2), n)
        hiss /= np.abs(hiss).max()
        crackle = np.interp(t, np.arange(0, 0.7, 0.011), 0.35 + 0.65 * rng.random(64) ** 2)
        y = 0.7 * hiss * crackle * np.exp(-t / 0.2)
        for start in rng.uniform(0.01, 0.3, 6):
            m = int(rng.uniform(0.035, 0.06) * SR)
            k = np.arange(m) / SR
            low = rng.uniform(260, 480)
            a = int(start * SR)
            bubble = np.sin(2 * np.pi * (low * k + low * 9 * k ** 2)) * np.sin(np.pi * np.arange(m) / m) ** 2
            y[a: a + m] += (0.5 * bubble)[: max(0, n - a)]
        save(f"Damage/toxic_damage_{i + 1}", to_loudness(cut(y, 0, n / SR, 0.2), -22))


def band(noise, low, high):
    """Noise between two frequencies, soft edges."""
    f = np.maximum(np.fft.rfftfreq(len(noise), 1 / SR), 1)
    gain = 1 / (1 + (low / f) ** 4) / (1 + (f / high) ** 4)
    y = np.fft.irfft(np.fft.rfft(noise) * gain, len(noise))
    return y / np.abs(y).max()


def body_hits():
    """A blow into a body: a dull thump that drops in pitch, a slap of cloth and skin on top. Nothing wet."""
    for i in range(4):
        rng = np.random.default_rng(70 + i)
        n = int(0.26 * SR)
        t = np.arange(n) / SR
        low = 62 + 7 * i
        thump = np.sin(2 * np.pi * (low * t + (95 + 12 * i) * 0.022 * (1 - np.exp(-t / 0.022)))) * np.exp(-t / 0.055)
        flesh = band(rng.standard_normal(n), 180, 750) * np.exp(-t / 0.035)
        slap = band(rng.standard_normal(n), 900, 2600 + 300 * i) * np.exp(-t / 0.011)
        y = np.tanh(1.6 * (0.9 * thump + 0.75 * flesh + 0.45 * slap))
        save(f"Damage/body_hit_{i + 1}", to_loudness(cut(y, 0, n / SR, 0.08, 0.001), -15))


def machine_gun():
    """The gunner's shot: the rifle shot a sixth lower, more weight below 160 Hz."""
    x = load(os.path.join(OUT, "ar_shot.mp3"))
    level = loudness(x)
    y = np.interp(np.arange(0, len(x) - 1, 0.84), np.arange(len(x)), x)
    f = np.fft.rfftfreq(len(y), 1 / SR)
    y = np.fft.irfft(np.fft.rfft(y) * (1 + 0.8 / (1 + (f / 160) ** 4)), len(y))
    save("Guns/mg_shot", to_loudness(cut(y, 0, len(y) / SR, 0.3, 0.001), level))


def main():
    if "hits" in sys.argv:
        body_hits()
        machine_gun()
        return
    if "toxic" in sys.argv:
        toxic_damage()
        return
    blob_deaths()
    if "blobs" in sys.argv:
        return
    toxic_damage()
    body_hits()
    machine_gun()
    steps = load("boss_steps.mp3")
    for i, start in enumerate(STEPS):
        x = cut(steps, start, start + STEP_LENGTH, 0.2, 0.002)
        save(f"Boss/boss_step_{i + 1:02d}", x / np.abs(x).max() * 0.94)
    for name, (source, start, end, fade, level) in CLIPS.items():
        save(name, to_loudness(cut(load(source), start, end, fade), level))


if __name__ == "__main__":
    main()
