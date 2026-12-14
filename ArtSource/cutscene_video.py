"""Joins the frames filmed by CutsceneRecorder (Tools > Crowds > Cutscenes > Film) with the sound into an mp4.

py ArtSource/cutscene_video.py <folder with 00000.jpg... and cues.txt> <out.mp4>      Needs ffmpeg and numpy.
The mix repeats CutscenePlayer.Hear: the television is muffled while the picture is on the street.
"""
import subprocess
import sys
from pathlib import Path

import numpy as np

RATE = 48000
ROOT = Path(__file__).resolve().parent.parent
folder, out = Path(sys.argv[1]), Path(sys.argv[2])
cues = [line.split("|") for line in (folder / "cues.txt").read_text(encoding="utf-8").split("\n") if line]
one = {c[0]: c[1:] for c in cues if c[0] in ("fps", "duration", "fade", "muffled")}
fps, duration, fade = one["fps"][0], float(one["duration"][0]), float(one["fade"][0])
cutoff, quiet = map(float, one["muffled"])
total = int(duration * RATE)
time = np.arange(total) / RATE


def load(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", str(ROOT / path), "-f", "f32le", "-ac", "2", "-ar", str(RATE), "-"],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.float32).reshape(-1, 2)


def add(track, sound, start, end, volume, loop=False):
    a, b = int(start * RATE), min(int(end * RATE), total)
    if loop:
        sound = np.tile(sound, (int(np.ceil((b - a) / len(sound))), 1))
    n = min(b - a, len(sound))
    piece = sound[:n] * volume
    edge = min(n // 2, RATE // 200)  # no clicks at the cuts
    ramp = np.linspace(0, 1, edge)[:, None]
    piece[:edge] *= ramp
    piece[n - edge:] *= ramp[::-1]
    track[a:a + n] += piece


def lowpass(track, frequency):
    spectrum = np.fft.rfft(track, axis=0)
    f = np.fft.rfftfreq(len(track), 1 / RATE)[:, None]
    return np.fft.irfft(spectrum / np.sqrt(1 + (f / frequency) ** 4), len(track), axis=0)


tv, night, fx = np.zeros((total, 2)), np.zeros((total, 2)), np.zeros((total, 2))
for kind, *c in cues:
    if kind in ("tv", "loop"):
        add(tv, load(c[0]), float(c[1]), float(c[2]), float(c[3]), kind == "loop")
    elif kind == "fx":  # where the camera is: never muffled
        add(fx, load(c[0]), float(c[1]), float(c[2]), float(c[3]))
    elif kind == "night":
        add(night, load(c[0]), 0, duration, float(c[3]), True)

street = np.zeros(total)
for kind, *c in cues:
    if kind == "shot" and c[3] == "1":
        street[(time >= float(c[1])) & (time < float(c[2]))] = 1
smooth = np.convolve(np.pad(street, 2400, "edge"), np.ones(2400) / 2400, "same")[2400:-2400][:, None]  # 50 ms
start = np.clip(time / 0.9, 0, 1)[:, None]
end = np.clip((duration - 0.1 - time) / fade, 0, 1)[:, None]
mix = (tv * (1 - smooth) + lowpass(tv, cutoff) * smooth * quiet) * start * end + night * (smooth + 0.08 * (1 - smooth)) * end + fx * end
mix *= min(1.0, 0.95 / max(1e-6, np.abs(mix).max()))
(folder / "mix.raw").write_bytes(mix.astype(np.float32).tobytes())
subprocess.run(["ffmpeg", "-v", "error", "-y", "-framerate", fps, "-i", str(folder / "%05d.jpg"), "-f", "f32le", "-ac", "2", "-ar", str(RATE),
                "-i", str(folder / "mix.raw"), "-af", "loudnorm=I=-18:TP=-1.5:LRA=14", "-ar", "48000", "-c:v", "libx264", "-crf", "21", "-preset", "slow", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k",
                "-shortest", "-movflags", "+faststart", str(out)], check=True)
print(out)
