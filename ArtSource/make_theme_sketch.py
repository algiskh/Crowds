"""Sketch of the game's main theme: 8 bars, D minor, 72 BPM, 26.7 s, loops without a seam.

A guide for generated music and ambients (Builds/Reports/Audio/index.html), not a final track. Everything is synthesized here.
Usage: py -I ArtSource/make_theme_sketch.py [out folder]   (numpy, ffmpeg on PATH)
Writes theme_melody / theme_drone / theme_full (.wav + .mp3) and theme.mid.
"""
import os
import struct
import subprocess
import sys
import wave

import numpy as np

SR = 44100
BPM = 72
BEAT = 60 / BPM
OUT = sys.argv[1] if len(sys.argv) > 1 else "Builds/Reports/Audio"
N = round(32 * BEAT * SR)

# (midi note, beats)
MELODY = [(69, 1), (74, 1), (77, 2),   (76, 3), (72, 1),   (74, 1), (69, 1), (70, 2),   (69, 4),
          (69, 1), (74, 1), (77, 2),   (76, 2), (79, 2),   (77, 1), (76, 1), (72, 2),   (74, 4)]
# one chord a bar: Dm C Bb A5 | Dm C F Dm
CHORDS = [(38, 50, 57, 65), (36, 48, 55, 64), (34, 46, 53, 62), (33, 45, 52, 57),
          (38, 50, 57, 65), (36, 48, 55, 64), (41, 48, 57, 60), (38, 50, 57, 62)]


def hz(note):
    return 440 * 2 ** ((note - 69) / 12)


def put(track, start, sound):
    """Adds a sound; a tail past the end goes to the beginning, so the loop has no seam."""
    at = (np.arange(len(sound)) + round(start * SR)) % N
    np.add.at(track, at, sound)


def key(note, seconds):
    """Electric piano with a soft hammer."""
    t = np.arange(int((seconds + 2.2) * SR)) / SR
    f = hz(note)
    bell = np.sin(2 * np.pi * f * 2 * t) * np.exp(-t * 5) * 1.1
    tone = np.sin(2 * np.pi * f * t + bell) + 0.25 * np.sin(2 * np.pi * f * 2 * t) * np.exp(-t * 3)
    return tone * np.exp(-t * 1.5) * np.minimum(t / 0.006, 1) * np.minimum((t[-1] - t) / 0.3, 1)


def pad(note, seconds):
    t = np.arange(int((seconds + 1.6) * SR)) / SR
    f = hz(note)
    tone = sum(np.sin(2 * np.pi * f * d * h * t + h + d) / h ** 1.8 for d in (0.998, 1, 1.0025) for h in (1, 2, 3))
    return tone * np.minimum(t / 1.5, 1) * np.minimum((t[-1] - t) / 1.6, 1)


def echo(track, beats, gain):
    return track + gain * np.roll(track, round(beats * BEAT * SR)) + gain ** 2 * np.roll(track, round(2 * beats * BEAT * SR))


def save(name, track):
    data = (track / np.abs(track).max() * 0.7 * 32767).astype("<i2")
    path = os.path.join(OUT, name)
    with wave.open(path + ".wav", "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", path + ".wav", "-b:a", "128k", path + ".mp3"], check=True)


def midi():
    def var(n):
        out = [n & 127]
        while n := n >> 7:
            out.insert(0, n & 127 | 128)
        return bytes(out)

    def chunk(events):
        events.sort(key=lambda e: (e[0], e[1]))
        body, now = b"", 0
        for tick, _, data in events:
            body += var(tick - now) + data
            now = tick
        body += b"\x00\xff\x2f\x00"
        return b"MTrk" + struct.pack(">I", len(body)) + body

    def note(events, channel, pitch, start, length):
        events.append((int(start * 480), 1, bytes([0x90 | channel, pitch, 88])))
        events.append((int((start + length) * 480), 0, bytes([0x80 | channel, pitch, 0])))

    lead, chords, at = [(0, 0, b"\xff\x51\x03" + round(60e6 / BPM).to_bytes(3, "big"))], [], 0
    for pitch, beats in MELODY:
        note(lead, 0, pitch, at, beats)
        at += beats
    for bar, chord in enumerate(CHORDS):
        for pitch in chord:
            note(chords, 1, pitch, bar * 4, 4)
    with open(os.path.join(OUT, "theme.mid"), "wb") as f:
        f.write(b"MThd" + struct.pack(">IHHH", 6, 1, 2, 480) + chunk(lead) + chunk(chords))


os.makedirs(OUT, exist_ok=True)
melody, drone, beat = np.zeros(N), np.zeros(N), 0
for pitch, beats in MELODY:
    put(melody, beat * BEAT, key(pitch, beats * BEAT))
    beat += beats
for bar, chord in enumerate(CHORDS):
    for pitch in chord:
        put(drone, bar * 4 * BEAT, pad(pitch, 4 * BEAT))
melody = echo(melody, 1.5, 0.3)
melody /= np.abs(melody).max()
drone /= np.abs(drone).max()
save("theme_melody", melody)
save("theme_drone", drone)
save("theme_full", melody + 0.75 * drone)
midi()
print(f"{N / SR:.2f} s, melody {beat} beats")
