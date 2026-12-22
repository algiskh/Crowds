"""Cheerful pop-punk sketch of the main theme: D major, 144 BPM, 16 bars, 26.7 s, loops without a seam (the .wav).

The same tune as make_theme_sketch.py (D minor, 72 BPM) with F, C and B flat raised a semitone, played twice:
the first pass is the plain tune over muted chugs, the second is bouncier, an octave thicker, with claps and "Hey!".
A guide for generated music (Builds/Reports/Audio/index.html), not a final track.
Usage: py -I ArtSource/make_theme_punk_sketch.py [out folder]   (numpy, ffmpeg on PATH)
Writes theme_punk_melody / theme_punk_full (.wav + .mp3) and theme_punk.mid.
"""
import os
import struct
import subprocess
import sys
import wave

import numpy as np

SR = 44100
BPM = 144
BEAT = 60 / BPM
OUT = sys.argv[1] if len(sys.argv) > 1 else "Builds/Reports/Audio"
N = round(64 * BEAT * SR)
RNG = np.random.default_rng(7)

# (midi note, beats), 8 bars
MELODY = [(69, 1), (74, 1), (78, 2),   (76, 3), (73, 1),   (74, 1), (69, 1), (71, 2),   (69, 4),
          (69, 1), (74, 1), (78, 2),   (76, 2), (79, 2),   (78, 1), (76, 1), (73, 2),   (74, 4)]
# guitar roots, one a bar: D A G A | D G A D
ROOTS = [50, 45, 43, 45, 50, 43, 45, 50]
# the second pass strikes long notes again, off the beat
BOUNCE = {1: [1], 2: [1.5, 0.5], 3: [1.5, 1.5], 4: [1.5, 1.5, 1]}


def hz(note):
    return 440 * 2 ** ((note - 69) / 12)


def put(track, beat, sound, gain=1.0):
    """Adds a sound; a tail past the end goes to the beginning, so the loop has no seam."""
    at = (np.arange(len(sound)) + round(beat * BEAT * SR)) % N
    np.add.at(track, at, sound * gain)


def band(x, low, high):
    """Soft band filter. On the whole track it is circular, so it keeps the loop."""
    f = np.fft.rfftfreq(len(x), 1 / SR)
    curve = 1 / np.sqrt(1 + (f / high) ** 6)
    if low:
        curve *= 1 / np.sqrt(1 + (low / np.maximum(f, 1e-3)) ** 4)
    return np.fft.irfft(np.fft.rfft(x) * curve, len(x))


def norm(x):
    return x / np.abs(x).max()


def string(freq, seconds, damp=1.0, vibrato=0.0):
    """A plucked string: high harmonics die first."""
    t = np.arange(int(seconds * SR)) / SR
    phase = 2 * np.pi * freq * t
    if vibrato:
        phase = phase + vibrato * np.sin(2 * np.pi * 5.5 * t) * np.clip((t - 0.15) / 0.2, 0, 1)
    out = sum(np.sin(phase * h + h) / h * np.exp(-t * damp * (0.8 + 0.3 * h)) for h in range(1, 19) if freq * h < 7000)
    return out * np.minimum(t / 0.002, 1) * np.minimum((t[-1] - t) / 0.012, 1)


def guitar(detune):
    """One rhythm take: power chords in eighths, muted chugs then open ones, through a fuzz and a cabinet."""
    dry = np.zeros(N)
    for bar in range(16):
        root, loud = ROOTS[bar % 8], bar >= 8
        for i in range(8):
            opened = loud or i in (0, 3, 6)
            length = BEAT * 0.5 * (0.97 if opened else 0.7)
            shift = RNG.uniform(0, 0.012)
            for n in (root, root + 7, root + 12):
                put(dry, bar * 4 + i * 0.5 + shift, string(hz(n) * detune, length, 1 if opened else 9), 1 if opened else 0.8)
    return norm(band(np.tanh(norm(dry) * 7), 90, 4200))


def notes():
    """(midi, start, beats) for both passes."""
    at = 0
    for again in (False, True):
        for pitch, beats in MELODY:
            for part in BOUNCE[beats] if again else [beats]:
                yield pitch, at, part
                at += part


def lead():
    dry = np.zeros(N)
    for pitch, at, beats in notes():
        put(dry, at, string(hz(pitch), beats * BEAT * 0.96, 0.5, 0.05))
        if at >= 32:
            put(dry, at, string(hz(pitch - 12), beats * BEAT * 0.96, 0.5, 0.05), 0.6)
    wet = band(np.tanh(norm(dry) * 4), 250, 5200)
    return norm(wet + 0.22 * np.roll(wet, round(0.75 * BEAT * SR)))


def bass():
    dry = np.zeros(N)
    for bar in range(16):
        for i in range(8):
            put(dry, bar * 4 + i * 0.5, string(hz(ROOTS[bar % 8] - 12), BEAT * 0.47, 1.5))
    return norm(band(np.tanh(norm(dry) * 2), 35, 1400))


def noise(seconds, decay, low, high):
    t = np.arange(int(seconds * SR)) / SR
    return norm(band(RNG.standard_normal(len(t)), low, high) * np.exp(-t * decay))


def drums():
    t = np.arange(int(0.3 * SR)) / SR
    kick = np.sin(2 * np.pi * (48 * t + 110 / 38 * (1 - np.exp(-38 * t)))) * np.exp(-t * 13) * np.minimum((0.3 - t) / 0.02, 1)
    body = np.sin(2 * np.pi * 190 * t) * np.exp(-t * 24)
    snare = norm(noise(0.3, 17, 900, 9000) + 0.6 * body)
    hat, crash = noise(0.07, 60, 7000, 15000), noise(1.6, 2.8, 3500, 14000)
    clap = np.zeros(int(0.22 * SR))
    for delay in (0, 0.011, 0.023):
        hit = noise(0.19, 28, 900, 3800)
        start = int(delay * SR)
        clap[start:start + len(hit)] += hit

    out = np.zeros(N)
    for bar in range(16):
        at = bar * 4
        fill = bar % 4 == 3
        for beat in (0, 1.5, 2, 2.5):
            put(out, at + beat, kick, 1.0)
        for i in range(8):
            put(out, at + i * 0.5, hat, 0.3 if i % 2 else 0.42)
        put(out, at + 1, snare, 0.85)
        if fill:                                     # marching roll in sixteenths into the next phrase
            for i in range(8):
                put(out, at + 2 + i * 0.25, snare, 0.35 + 0.07 * i)
        else:
            put(out, at + 3, snare, 0.85)
        if bar % 4 == 0:
            put(out, at, crash, 0.5)
        if bar >= 8 and not fill:
            put(out, at + 1, clap, 0.5)
            put(out, at + 3, clap, 0.5)
    return norm(np.tanh(out * 1.2))


def hey():
    """A gang shouting "Hey!": buzzing voices through vowel resonances that slide from "eh" to "ee"."""
    size = int(0.34 * SR)
    t = np.arange(size) / SR
    out = np.zeros(size)
    for base in (215, 236, 262, 290, 330):
        f = base * RNG.uniform(0.98, 1.02) * (1 + 0.12 * np.exp(-t * 14) - 0.35 * t)
        phase = 2 * np.pi * np.cumsum(f) / SR + RNG.uniform(0, 6)
        slide = np.clip((t - 0.09) / 0.14, 0, 1)
        voice = np.zeros(size)
        for h in range(1, 24):
            gain = 0.0
            for low, high, width, level in ((680, 400, 130, 1), (2000, 2500, 220, 0.6), (2900, 3200, 300, 0.35)):
                centre = low + (high - low) * slide
                gain = gain + level * np.exp(-((f * h - centre) / width) ** 2)
            voice += np.sin(phase * h) * gain
        late = int(RNG.uniform(0, 0.014) * SR)
        out[late:] += voice[:size - late]
    out = norm(out) + 0.35 * norm(band(RNG.standard_normal(size), 900, 4000)) * np.exp(-t * 30)
    return norm(out * np.minimum(t / 0.015, 1) * np.minimum((t[-1] - t) / 0.12, 1))


def shouts():
    out, shout = np.zeros(N), hey()
    for beat in (12, 13, 28, 29):                    # answers at the ends of the phrases
        put(out, beat, shout)
    for bar in (8, 9, 10, 12, 13, 14):
        put(out, bar * 4 + 3, shout)
    for bar in (11, 15):
        put(out, bar * 4, shout)
        put(out, bar * 4 + 1, shout)
    return norm(out)


def save(name, left, right):
    data = np.stack([left, right], 1)
    data *= min(0.11 / np.sqrt((data ** 2).mean()), 0.85 / np.abs(data).max())    # about as loud as the calm sketch
    data = (data * 32767).astype("<i2")
    path = os.path.join(OUT, name)
    with wave.open(path + ".wav", "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", path + ".wav", "-b:a", "192k", path + ".mp3"], check=True)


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
        events.append((int(start * 480), 1, bytes([0x90 | channel, pitch, 100])))
        events.append((int((start + length) * 480), 0, bytes([0x80 | channel, pitch, 0])))

    tune, chords = [(0, 0, b"\xff\x51\x03" + round(60e6 / BPM).to_bytes(3, "big"))], []
    for pitch, at, beats in notes():
        note(tune, 0, pitch, at, beats)
    for bar in range(16):
        for add in (0, 7, 12):
            note(chords, 1, ROOTS[bar % 8] + add, bar * 4, 4)
    with open(os.path.join(OUT, "theme_punk.mid"), "wb") as f:
        f.write(b"MThd" + struct.pack(">IHHH", 6, 1, 2, 480) + chunk(tune) + chunk(chords))


os.makedirs(OUT, exist_ok=True)
tune = lead()
left, right = guitar(0.998), guitar(1.002)
middle = 0.36 * tune + 0.5 * bass() + 1.1 * drums() + 0.75 * shouts()
save("theme_punk_melody", tune, tune)
save("theme_punk_full", np.tanh(middle + 0.45 * left + 0.13 * right), np.tanh(middle + 0.45 * right + 0.13 * left))
midi()
print(f"{N / SR:.2f} s")
