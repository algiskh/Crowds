"""Winter level sounds from the recordings in ArtSource/Sounds (Docs/FootstepsFeature.md, Docs/WinterLevelFeature.md).

  slow_steps_snow.mp3        → Assets/_Sounds/Footsteps/step_snow_NN.wav      (the player)
  fast_steps_snow.mp3        → Assets/_Sounds/Footsteps/mob_snow_NN.wav       (the nearest zombies, one by one)
                             → Assets/_Sounds/Crowd/crowd_snow_loop.wav       (a running crowd: many runners overlaid)
  snowstorm*.mp3, snow_acceleration2.mp3 → Assets/_Sounds/Winter/*.ogg        (seamless ambience loop, two gusts)
  inhuman_roar_intro.mp3     → Assets/_Sounds/Winter/inhuman_roar.ogg         (muffled; then the soldier looks round)
  human_roar_intro_1.mp3     → Assets/_Sounds/Winter/human_cry.ogg            (the soldiers die; the storm swallows it)
  reloading_voice_N.mp3      → Assets/_Sounds/Winter/reload_voice_N.ogg       (soldier N calls out that he reloads)

Needs ffmpeg on PATH and numpy. Usage: python ArtSource/make_winter_sounds.py
"""
import os
import subprocess

import numpy as np

import make_footstep_sounds as fs
from make_footstep_sounds import SR

OUT_WINTER = os.path.join(fs.ROOT, "Assets", "_Sounds", "Winter")
HQ = 44100


def steps(name, min_len, max_len, peak_range):
    """Footfalls of a snow recording. Snow swells up slowly, so the onset detector for hard floors misses it: here a
    step is a loud stretch of the smoothed envelope. Too short / too long / too loud (stumbles) ones are dropped."""
    x = fs.load(name, "highpass=f=80")
    hop = int(SR * 0.01)
    db = fs.envelope_db(x, hop)
    env = 10 * np.log10(np.convolve(10 ** (db / 10), np.ones(7) / 7, "same"))
    floor = np.percentile(env, 10)
    loud = env > floor + (np.percentile(env, 97) - floor) * 0.5
    segments, start = [], None
    for i, on in enumerate(np.append(loud, False)):
        if on and start is None:
            start = i
        elif not on and start is not None:
            if segments and start - segments[-1][1] < 8:
                segments[-1][1] = i
            else:
                segments.append([start, i])
            start = None
    clips = []
    for a, b in segments:
        if min_len <= (b - a) * 0.01 <= max_len and peak_range[0] <= db[a:b].max() <= peak_range[1]:
            clips.append(fs.shape(x[max(0, (a - 2) * hop):(b + 4) * hop], 0.01, 0.08))
    return clips


def write(prefix, clips):
    for old in os.listdir(fs.OUT_STEPS):
        if old.startswith(prefix) and old.endswith(".wav"):
            i = old[len(prefix):-4]
            if not i.isdigit() or int(i) > len(clips):
                os.remove(os.path.join(fs.OUT_STEPS, old))
    for i, c in enumerate(clips, 1):
        fs.save(os.path.join(fs.OUT_STEPS, f"{prefix}{i:02d}.wav"), c)
    print(f"{prefix}: {len(clips)} clips, {', '.join(f'{len(c) / SR:.2f}' for c in clips)} s")


def crowd(clips, seconds=12.0, runners=16, seed=5):
    """Runners at their own pace, pitch and distance, summed on a ring: the loop has no seam."""
    rng = np.random.default_rng(seed)
    out = np.zeros(int(seconds * SR))
    for r in range(runners):
        pitch, gain = rng.uniform(0.8, 1.12), rng.uniform(0.3, 1.0)
        pace = seconds / round(seconds * rng.uniform(2.0, 3.1))  # a whole number of steps per loop
        t = rng.uniform(0, pace)
        while t < seconds:
            c = clips[rng.integers(len(clips))]
            c = np.interp(np.arange(0, len(c) - 1, pitch), np.arange(len(c)), c)
            if gain < 0.6:  # further away: duller
                c = np.convolve(c, np.ones(4) / 4, "same")
            at = int((t + rng.normal(0, 0.025)) * SR)
            idx = (at + np.arange(len(c))) % len(out)
            np.add.at(out, idx, c * gain * rng.uniform(0.7, 1.0))
            t += pace
    out *= 10 ** (-20 / 20) / np.sqrt(np.mean(out ** 2))
    return np.tanh(out * 1.1) / 1.1  # rounds the odd spike off


def load_stereo(name, filters="anull"):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", os.path.join(fs.SRC, name), "-map", "0:a:0", "-af", filters, "-ac", "2",
                          "-ar", str(HQ), "-f", "f32le", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.float32).reshape(-1, 2).astype(np.float64)


def save_ogg(name, x, rms_db):
    x = x * 10 ** (rms_db / 20) / np.sqrt(np.mean(x ** 2))
    x *= min(1.0, 0.95 / np.abs(x).max())
    os.makedirs(OUT_WINTER, exist_ok=True)
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(HQ), "-ac", "2", "-i", "-", "-c:a",
                    "libvorbis", "-q:a", "6", os.path.join(OUT_WINTER, name)], input=x.astype(np.float32).tobytes(), check=True)
    print(f"{name}: {len(x) / HQ:.2f} s, rms {20 * np.log10(np.sqrt(np.mean(x ** 2))):.1f} dB, peak {20 * np.log10(np.abs(x).max()):.1f} dB")


def seamless(x, xfade=2.5, trim=0.15):
    x = x[int(trim * HQ):-int(trim * HQ)]  # mp3 padding
    n = int(xfade * HQ)
    t = np.linspace(0, np.pi / 2, n)[:, None]
    body = x[:-n].copy()
    body[:n] = x[:n] * np.sin(t) + x[-n:] * np.cos(t)
    return body


def gust(x, fade_out=0.7):
    n = int(fade_out * HQ)
    x[-n:] *= np.linspace(1, 0, n)[:, None] ** 2
    return x


def lost_in_storm(x, clear=1.0, gone=2.8, tail=0.5):
    """A cry near by that the blizzard swallows: duller and quieter until nothing is left at `gone` seconds (the camera goes
    up 2.6 s after the player's death, IntroLevel._flyOutDelay; the cry starts StormAudio._cryDelay after it)."""
    x = np.concatenate([x, np.zeros((int(tail * HQ), 2))])
    n = len(x)
    f = np.fft.rfftfreq(n, 1 / HQ)[:, None]
    spectrum = np.fft.rfft(x, axis=0)
    echo = np.zeros_like(x)  # the open field answers, dull
    far = np.fft.irfft(spectrum / (1 + (f / 900) ** 2), n, axis=0)
    for at, gain in ((0.21, 0.35), (0.43, 0.22), (0.7, 0.12)):
        a = int(at * HQ)
        echo[a:] += far[:n - a] * gain
    k = np.clip((np.arange(n) / HQ - clear) / (gone - clear), 0, 1)[:, None]
    cuts = [4200, 1800, 800, 380]  # crossfaded one into the next
    bands = [np.fft.irfft(spectrum / (1 + (f / c) ** 4), n, axis=0) for c in cuts]
    out = sum(b * np.clip(1 - np.abs(k * (len(cuts) - 1) - i), 0, 1) for i, b in enumerate(bands))
    return (out + echo) * (1 - k)


def main():
    write("step_snow_", steps("slow_steps_snow.mp3", 0.26, 0.45, (-31.0, -23.0))[:12])
    run = steps("fast_steps_snow.mp3", 0.2, 0.4, (-60.0, 0.0))
    write("mob_snow_", run[:10])
    fs.save(os.path.join(fs.OUT_CROWD, "crowd_snow_loop.wav"), crowd(run))

    save_ogg("snowstorm_loop.ogg", seamless(load_stereo("snowstorm.mp3")), -22.0)
    save_ogg("snowstorm_turn.ogg", gust(load_stereo("snowstorm_acceleration.mp3")), -18.0)
    save_ogg("snowstorm_gust.ogg", gust(load_stereo("snow_acceleration2.mp3")), -17.0)
    # Far away, through the blizzard: muffled and quiet.
    save_ogg("inhuman_roar.ogg", gust(load_stereo("inhuman_roar_intro.mp3", "lowpass=f=650,lowpass=f=900"), 0.3), -23.0)
    save_ogg("human_cry.ogg", lost_in_storm(load_stereo("human_roar_intro_1.mp3")), -21.0)
    for i in (1, 2):
        save_ogg(f"reload_voice_{i}.ogg", gust(load_stereo(f"reloading_voice_{i}.mp3", "highpass=f=120"), 0.08), -16.0)


if __name__ == "__main__":
    main()
