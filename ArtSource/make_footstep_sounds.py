"""Footstep one-shots and crowd-run loops from the recordings in ArtSource/Sounds (Docs/FootstepsFeature.md).

Steps: every footfall of a walking recording becomes its own clip (onset detection), single-step recordings get
pitched/EQ'd variants. All are mono 22.05 kHz, trimmed with short fades, peak-normalised to -6 dBFS.
Loops: the steady middle of the stampede / runner recordings with an equal-power crossfade at the seam.

Output: Assets/_Sounds/Footsteps/step_<surface>_NN.wav, Assets/_Sounds/Crowd/{crowd_run,zombie_run}_loop.wav
Needs ffmpeg on PATH and numpy. Usage: python ArtSource/make_footstep_sounds.py
"""
import os
import subprocess
import wave

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "ArtSource", "Sounds")
OUT_STEPS = os.path.join(ROOT, "Assets", "_Sounds", "Footsteps")
OUT_CROWD = os.path.join(ROOT, "Assets", "_Sounds", "Crowd")
SR = 22050


def load(name, filters=None):
    cmd = ["ffmpeg", "-v", "error", "-i", os.path.join(SRC, name)]
    if filters:
        cmd += ["-af", filters]
    cmd += ["-ac", "1", "-ar", str(SR), "-f", "f32le", "-"]
    return np.frombuffer(subprocess.run(cmd, capture_output=True, check=True).stdout, np.float32).copy()


def save(path, x):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    pcm = (np.clip(x, -1, 1) * 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


def envelope_db(x, hop):
    n = len(x) // hop
    rms = np.sqrt(np.mean(x[: n * hop].reshape(n, hop) ** 2, axis=1))
    return 20 * np.log10(rms + 1e-9)


def onsets(x, min_gap=0.25, rel=0.6):
    """Footfall starts: envelope peaks above floor + rel × range, then walked back to where the rise begins."""
    hop = int(SR * 0.005)
    db = envelope_db(x, hop)
    floor, peak = np.percentile(db, 10), db.max()
    thr = floor + (peak - floor) * rel
    gap = int(min_gap / 0.005)
    peaks = []
    for i in range(1, len(db) - 1):
        if db[i] > thr and db[i] >= db[i - 1] and db[i] >= db[i + 1]:
            if peaks and i - peaks[-1] < gap:
                if db[i] > db[peaks[-1]]:
                    peaks[-1] = i
                continue
            peaks.append(i)
    starts = []
    for p in peaks:
        i = p
        while i > 0 and db[i - 1] > db[p] - 18 and p - i < 16:  # back up ≤ 80 ms to the attack start
            i -= 1
        starts.append(i * hop)
    return starts


def shape(x, fade_in=0.004, fade_out=0.06, peak_db=-6.0):
    x = x.astype(np.float64)
    fi, fo = int(SR * fade_in), int(SR * fade_out)
    x[:fi] *= np.linspace(0, 1, fi)
    if len(x) > fo:
        x[-fo:] *= np.linspace(1, 0, fo) ** 2
    peak = np.abs(x).max()
    return x * (10 ** (peak_db / 20) / peak) if peak > 0 else x


def slice_steps(x, max_len, tail_gap=0.03):
    starts = onsets(x)
    clips = []
    for k, s in enumerate(starts):
        s0 = max(0, s - int(SR * 0.01))
        end = s0 + int(SR * max_len)
        if k + 1 < len(starts):
            end = min(end, starts[k + 1] - int(SR * tail_gap))
        if end - s0 > int(SR * 0.12):
            clips.append(shape(x[s0:end]))
    return clips


def keep_loudest(clips, n):
    """The n clips with the strongest attack (quiet scuffs between steps are dropped)."""
    ranked = sorted(clips, key=lambda c: -np.abs(c[: int(SR * 0.08)]).max() / (np.abs(c).max() + 1e-9))
    return ranked[:n]


def variants(name, n, filters, max_len):
    """Single-step recording → n variants (pitch via asetrate + a little EQ), first one untouched."""
    out = [shape(trim(load(name))[: int(SR * max_len)])]
    for f in filters[: n - 1]:
        out.append(shape(trim(load(name, f))[: int(SR * max_len)]))
    return out


def trim(x, thr_db=-50):
    hop = int(SR * 0.005)
    db = envelope_db(x, hop)
    loud = np.where(db > db.max() + thr_db)[0]
    if len(loud) == 0:
        return x
    return x[max(0, loud[0] * hop - int(SR * 0.005)): min(len(x), (loud[-1] + 1) * hop + int(SR * 0.02))]


def pitch(f):
    return f"asetrate={int(SR * f)},aresample={SR}"


def write_set(surface, clips):
    for old in os.listdir(OUT_STEPS) if os.path.isdir(OUT_STEPS) else []:
        if old.startswith(f"step_{surface}_") and old.endswith(".wav"):
            os.remove(os.path.join(OUT_STEPS, old))
    for i, c in enumerate(clips, 1):
        save(os.path.join(OUT_STEPS, f"step_{surface}_{i:02d}.wav"), c)
    print(f"{surface}: {len(clips)} clips, {', '.join(f'{len(c) / SR:.2f}' for c in clips)} s")


def loop(name, start, end, xfade, rms_db=-20.0, filters=None):
    x = load(name, filters).astype(np.float64)
    seg = x[int(start * SR): int(end * SR)]
    n = int(xfade * SR)
    t = np.linspace(0, np.pi / 2, n)
    head, tail = seg[:n], seg[-n:]
    body = seg[:-n].copy()
    body[:n] = head * np.sin(t) + tail * np.cos(t)  # the end flows into the start: seamless when looped
    body *= 10 ** (rms_db / 20) / np.sqrt(np.mean(body ** 2))
    peak = np.abs(body).max()
    if peak > 0.95:
        body *= 0.95 / peak
    return body


def main():
    os.makedirs(OUT_STEPS, exist_ok=True)
    concrete = keep_loudest(slice_steps(load("fast-walking-on-a-concrete-surface.mp3"), 0.32), 10)
    write_set("concrete", concrete)
    # Echoing hall: keep the reverb tail, it is the point of the tile set.
    write_set("tile", keep_loudest(slice_steps(load("echo-footsteps.mp3"), 0.75), 8))
    # Soft thuds (very bassy recording): cut the sub rumble, a little high shelf so it reads on phone speakers.
    write_set("grass", keep_loudest(slice_steps(load("steps-28.mp3", "highpass=f=70,treble=g=6:f=2500"), 0.38), 8))
    write_set("gravel", variants("snow-step.mp3", 4, [pitch(0.9), pitch(1.1) + ",treble=g=3", pitch(0.97) + ",bass=g=-3"], 0.4))
    write_set("wood", variants("a-clear-short-step-with-heels-on-a-wooden-floor.mp3", 4,
                               [pitch(0.88) + ",lowpass=f=4000", pitch(0.8) + ",lowpass=f=3000", pitch(0.94)], 0.4))
    write_set("water", variants("step-into-a-puddle-of-swamp-mud.mp3", 4,
                                [pitch(0.9), pitch(1.12), pitch(0.82) + ",lowpass=f=3500"], 0.6))
    # Ice: the concrete steps made crisp (no body, a little higher).
    ice = [shape(c) for c in (
        np.frombuffer(subprocess.run(
            ["ffmpeg", "-v", "error", "-f", "f32le", "-ar", str(SR), "-ac", "1", "-i", "-", "-af",
             pitch(1.12) + ",highpass=f=350,treble=g=5", "-f", "f32le", "-"],
            input=c.astype(np.float32).tobytes(), capture_output=True, check=True).stdout, np.float32).astype(np.float64)
        for c in concrete[:6])]
    write_set("ice", ice)

    save(os.path.join(OUT_CROWD, "crowd_run_loop.wav"), loop("bd1ff0824ca0471.mp3", 0.6, 8.2, 0.6))
    save(os.path.join(OUT_CROWD, "zombie_run_loop.wav"), loop("0deb38fcfee6865.mp3", 1.2, 21.5, 0.8, rms_db=-22.0))
    print("loops written to", OUT_CROWD)


if __name__ == "__main__":
    main()
