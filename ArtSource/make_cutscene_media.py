"""Media of the cutscene "The call" (Docs/CutsceneFeature.md).

  py ArtSource/make_cutscene_media.py

ArtSource/Cutscene/tv_snapshotN.png -> Assets/Textures/Cutscene/tv_<channel>.jpg (4:3, black edges cut)
ArtSource/Cutscene/tv_*.mp3         -> Assets/_Sounds/Cutscene/*.ogg (mono, one loudness)
ArtSource/Sounds/mess_sound{1,2}.mp3 -> phone_mess.ogg (both looped, as heard from the phone's speaker)
ArtSource/Sounds/phone_scream_1.mp3 -> phone_scream.ogg (the end of the call, from the phone's speaker)
ArtSource/Sounds/intro_thrilling_sound_1.mp3 -> thriller.ogg (after "What the hell?")
ArtSource/Sounds/dinery_thrilling_sound_1.mp3 -> diner_thriller.ogg; zombie_dead{1,2}.mp3 -> the moans of diner_crowd.ogg (the intro of the diner)
ArtSource/Textures/wok.png -> Wok_Box.jpg (the unfolded carton, 256 px)
made here: tv_static.ogg, night_crickets.ogg, phone_*.ogg, room_hum.ogg, pickup_*.ogg, sign_crunch.ogg, diner_boards.ogg, Wood_Panelling.jpg,
           Sign_NoParking.jpg, phone_jody.jpg
ArtSource/Cutscene/pizza_box*.png  -> Pizza_Box.jpg (lid), Pizza_Inside.jpg (bottom with the crusts), 256 px
ArtSource/Textures/{floor_wood_seamless,furniture_wood,sofa_leather,metal_ceiling} -> 512 px; cell_phone.png -> Cell_Phone.jpg (atlas, 512 px)
"""
import os
import subprocess

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "ArtSource", "Cutscene")
TEX = os.path.join(ROOT, "Assets", "Textures", "Cutscene")
SND = os.path.join(ROOT, "Assets", "_Sounds", "Cutscene")
SR = 44100
SCREAM = 2.6  # s of the scream that are heard before the call is cut off

# The "please stand by" voice is tv_sound_3, the card with these words is tv_snapshot5: paired by content, not by number.
PICTURES = {"weather": 1, "talkshow": 2, "standby": 5, "music": 4, "signoff": 3}
SOUNDS = {"tv_weather": ("tv_sound_1", 0.1), "tv_talkshow": ("tv_sound_2", 0.1), "tv_standby": ("tv_sound_3", 0.1),
          "tv_music": ("tv_sound_4", 0.1), "tv_signoff": ("tv_sound_5", 0.1), "tv_glitch": ("tv_glitch", 0.13)}


def picture(name, number):
    im = Image.open(os.path.join(SRC, f"tv_snapshot{number}.png")).convert("RGB")
    w, h = im.size
    im = im.crop((int(w * .014), int(h * .012), int(w * .986), int(h * .982))).resize((1024, 768), Image.LANCZOS)
    im.save(os.path.join(TEX, f"tv_{name}.jpg"), quality=92)


def save(name, x):
    """x: float mono, or (n, 2)."""
    x = np.asarray(x, np.float32)
    ch = 1 if x.ndim == 1 else x.shape[1]
    subprocess.run(["ffmpeg", "-y", "-v", "error", "-f", "f32le", "-ar", str(SR), "-ac", str(ch), "-i", "-", "-c:a", "libvorbis",
                    "-q:a", "5", os.path.join(SND, name + ".ogg")], input=x.tobytes(), check=True)


def sound(name, source, rms):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", os.path.join(SRC, source + ".mp3"), "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"],
                         capture_output=True, check=True).stdout
    x = np.frombuffer(raw, np.float32).copy()
    x = np.tanh(x * rms / max(1e-6, np.sqrt(np.mean(x * x))))  # loudness, soft limit
    n = int(.01 * SR)
    x[:n] *= np.linspace(0, 1, n)
    x[-n:] *= np.linspace(1, 0, n)
    save(name, x)


def loop(x, fade):
    """Crossfades the tail into the head."""
    n = int(fade * SR)
    k = np.linspace(0, 1, n)
    if x.ndim == 2:
        k = k[:, None]
    x[:n] = x[:n] * np.sqrt(k) + x[-n:] * np.sqrt(1 - k)
    return x[:-n]


def band(noise, lo, hi):
    f = np.fft.rfft(noise)
    q = np.fft.rfftfreq(len(noise), 1 / SR)
    f *= np.clip((q - lo * .7) / (lo * .3 + 1), 0, 1) * np.clip((hi * 1.3 - q) / (hi * .3), 0, 1)
    return np.fft.irfft(f, len(noise))


def static():
    r = np.random.default_rng(3)
    n = int(4.5 * SR)
    x = band(r.normal(size=n), 500, 8500)
    x /= np.abs(x).max()
    t = np.arange(n) / SR
    crackle = band((r.random(n) < 25 / SR) * r.normal(size=n) * 30, 800, 6000)
    save("tv_static", loop(x * (.34 + .03 * np.sin(t * 40)) + np.clip(crackle, -.4, .4), .5))


def crickets():
    r = np.random.default_rng(7)
    n = int(12.6 * SR)
    out = np.zeros((n, 2))
    for freq, period, pulses, pan, gain in ((4350, .62, 3, .2, .5), (4620, .71, 4, .85, .32), (4120, .55, 3, .6, .2), (3900, .93, 5, .4, .14)):
        t0 = r.random() * period
        while t0 < n / SR - .3:
            for p in range(pulses):
                m = int(.021 * SR)
                a = int((t0 + p * .036) * SR)
                t = np.arange(m) / SR
                s = np.sin(2 * np.pi * freq * (1 + .004 * r.normal()) * t) * np.hanning(m) * gain * (.6 + .4 * p / pulses)
                out[a:a + m] += np.stack([s * (1 - pan), s * pan], 1)
            t0 += period * (1 + .06 * r.normal())
            if r.random() < .06:
                t0 += r.random() * 1.4
    for c in range(2):
        out[:, c] += band(r.normal(size=n), 90, 420) * .09  # the night air
    save("night_crickets", loop(out * .5, .6))


def panelling():
    """Dark 70s wood panels, 8 boards of uneven width, grain along V."""
    r = np.random.default_rng(11)
    w = h = 1024
    img = np.zeros((h, w, 3))
    edges = np.cumsum([0, 148, 96, 148, 120, 148, 96, 148, 120])
    yy = np.arange(h)[:, None] / h
    for a, b in zip(edges[:-1], edges[1:]):
        bw = b - a
        base = np.array([118, 72, 38]) * (.86 + .24 * r.random())
        streak = np.array(Image.fromarray((r.random((8, bw)) * 255).astype(np.uint8)).resize((bw, h), Image.BICUBIC)) / 255
        streak = np.roll(streak, r.integers(h), 0)
        fine = np.repeat(r.random((1, bw)), h, 0)
        xx = np.arange(bw)[None] / bw
        rings = np.sin((xx * 9 + 1.1 * np.sin(yy * 2 * np.pi + r.random() * 6) * np.exp(-((xx - .5) * 2.4) ** 2)) * 2 * np.pi)
        v = .82 + .14 * streak + .12 * fine + .07 * rings
        groove = np.clip(np.minimum(np.arange(bw), bw - 1 - np.arange(bw)) / 5, 0, 1)[None]
        img[:, a:b] = base * (v * (.25 + .75 * groove))[..., None]
    Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).save(os.path.join(TEX, "Wood_Panelling.jpg"), quality=90)


def trailer():
    """Floor, furniture, leather, ceiling of the trailer: seamless pictures of ArtSource/Textures at 512 px. Of the ceiling one panel."""
    src = os.path.join(ROOT, "ArtSource", "Textures")
    for name, source, box in (("Floor_Wood", "floor_wood_seamless.jpg", None), ("Furniture_Wood", "furniture_wood.jpg", None),
                              ("Sofa_Leather", "sofa_leather.png", None), ("Metal_Ceiling", "metal_ceiling.jpg", (1999, 1391, 3997, 2801))):
        im = Image.open(os.path.join(src, source)).convert("RGB").crop(box) if box else Image.open(os.path.join(src, source)).convert("RGB")
        im.resize((512, 512), Image.LANCZOS).save(os.path.join(TEX, name + ".jpg"), quality=86)


# View of the phone: its box in ArtSource/Textures/cell_phone.png, its place in the atlas (x, y, w, h). The places are repeated in SoftMesh.Phone.
PHONE = {"front": ((153, 41, 592, 1082), (2, 6, 211, 500)), "right": ((1605, 46, 1810, 1082), (217, 6, 98, 500)),
         "left": ((239, 1165, 442, 1985), (319, 6, 98, 500)), "back": ((818, 46, 1278, 1089), (421, 6, 89, 202)),
         "top": ((769, 1487, 1359, 1709), (421, 214, 89, 33)), "bottom": ((1480, 1494, 1981, 1686), (421, 253, 89, 33))}


def cell_phone():
    """Six views of the phone moved close together: 2048 -> 512 px. The grey round them is covered with the colour of the edge."""
    whole = Image.open(os.path.join(ROOT, "ArtSource", "Textures", "cell_phone.png")).convert("RGB")
    atlas = Image.new("RGB", (512, 512), (40, 44, 54))
    for box, (x, y, w, h) in PHONE.values():
        im = whole.crop(box)
        flat = np.asarray(im.filter(ImageFilter.MedianFilter(5))).astype(int)
        out = np.asarray(im).copy()
        solid = np.abs(flat - 54).max(2) > 13
        for row, line in zip(out, solid):
            at = np.flatnonzero(line)
            if len(at) > 30:
                a, b = at[0] + 6, at[-1] - 6  # past the light outline
                row[:a], row[b:] = row[a], row[b]
        good = [i for i, line in enumerate(solid) if line.sum() > out.shape[1] * .6]
        out[:good[0] + 4], out[good[-1] - 4:] = out[good[0] + 4], out[good[-1] - 4]
        im = Image.fromarray(out).resize((w, h), Image.LANCZOS)
        atlas.paste(im.resize((w + 4, h + 4)), (x - 2, y - 2))  # the edge goes on round the picture: no seams in the mip levels
        atlas.paste(im, (x, y))
    atlas.save(os.path.join(TEX, "Cell_Phone.jpg"), quality=88)


def pizza():
    """Lid and inside of the pizza box from the drawings, as coarse as the other textures of the game."""
    for name, source, box in (("Pizza_Box", "pizza_box", (10, 8, 1008, 996)), ("Pizza_Inside", "pizza_box2", (40, 32, 992, 1006))):
        im = Image.open(os.path.join(SRC, source + ".png")).convert("RGB").crop(box)
        im = im.resize((256, 256), Image.LANCZOS).filter(ImageFilter.MedianFilter(3))  # no cardboard grain, flat spots of colour
        im.save(os.path.join(TEX, name + ".jpg"), quality=88)


def wok():
    """The unfolded carton as it is drawn; SoftMesh.Carton knows where its sides are."""
    im = Image.open(os.path.join(ROOT, "ArtSource", "Textures", "wok.png")).convert("RGB")
    im.resize((256, 256), Image.LANCZOS).save(os.path.join(TEX, "Wok_Box.jpg"), quality=88)


def signs():
    """Bob's board and the screen of the phone."""
    r = np.random.default_rng(9)
    im = Image.new("RGB", (256, 158), (222, 219, 205))
    d = ImageDraw.Draw(im)
    red = (176, 34, 28)
    d.rectangle((7, 7, 248, 150), outline=red, width=6)
    font = ImageFont.truetype("impact.ttf", 60)
    for text, y in (("NO", 8), ("PARKING", 74)):  # painted by hand: every letter a bit its own way
        x = 128 - sum(d.textlength(c, font) + 3 for c in text) / 2
        for c in text:
            d.text((x, y + int(r.integers(-3, 4))), c, font=font, fill=red)
            x += d.textlength(c, font) + 3
    im.filter(ImageFilter.GaussianBlur(.6)).save(os.path.join(TEX, "Sign_NoParking.jpg"), quality=90)

    small = Image.new("L", (48, 48), 0)
    d = ImageDraw.Draw(small)
    d.fontmode = "1"
    font = ImageFont.truetype("arialbd.ttf", 11)
    d.text((24 - d.textlength("ДЖОДИ", font) / 2, 5), "ДЖОДИ", font=font, fill=255)
    d.arc((14, 24, 34, 50), 200, 340, fill=255, width=4)  # a handset
    d.rectangle((12, 32, 18, 38), fill=255)
    d.rectangle((30, 32, 36, 38), fill=255)
    ink = np.array(small.resize((192, 192), Image.NEAREST))[..., None] / 255
    grid = np.where((np.arange(192) % 4 == 0)[:, None] | (np.arange(192) % 4 == 0)[None], .93, 1.)[..., None]
    lcd = np.array([150, 205, 96]) * grid * (1 - ink) + np.array([26, 44, 22]) * ink
    Image.fromarray(lcd.astype(np.uint8)).save(os.path.join(TEX, "phone_jody.jpg"), quality=92)


def phone():
    t = np.arange(int(4.7 * SR)) / SR
    beat = np.mod(t, 1.6)  # the same beat as CutsceneMover's
    on = np.clip(beat / .03, 0, 1) * np.clip((.9 - beat) / .04, 0, 1)
    r = np.random.default_rng(4)
    motor = np.tanh(2.2 * np.sin(2 * np.pi * 158 * t) + .8 * np.sin(2 * np.pi * 316 * t + 1)) * .4
    table = band(r.normal(size=len(t)), 300, 2400) * (np.sin(2 * np.pi * 79 * t) > .2) * .5  # rattles on the wood
    save("phone_buzz", (motor + table) * on * .5)
    n = int(.06 * SR)
    save("phone_click", band(r.normal(size=n), 900, 5000) * np.exp(-np.arange(n) / SR * 90) * 1.2)
    t = np.arange(int(2.2 * SR)) / SR
    beat = np.mod(t, .7)
    save("phone_beeps", np.sin(2 * np.pi * 425 * t) * np.clip(beat / .01, 0, 1) * np.clip((.35 - beat) / .01, 0, 1) * .4)


def hum():
    """The room while Ray talks: the fridge, the empty air of the television. From T.Phone to T.Bob of the builder.
    Steps back while Jody is on the line (T.Call .. T.HangUp): her end has to be heard."""
    r = np.random.default_rng(15)
    n = int((48 - 24.6) * SR)
    t = np.arange(n) / SR
    x = np.sin(2 * np.pi * 60 * t) * .05 + np.sin(2 * np.pi * 120 * t + .6) * .07 + np.sin(2 * np.pi * 240 * t) * .015
    call = np.clip((t - 2.8) / .6, 0, 1) * np.clip((43.1 - 24.6 + .8 - t) / .8, 0, 1)
    x = (x + band(r.normal(size=n), 80, 500) * .05) * (1 - .4 * call) + band(r.normal(size=n), 1800, 7000) * .035 * (1 - .75 * call)
    save("room_hum", x * np.clip(t / 2.5, 0, 1) * np.clip((t[-1] - t) / .05, 0, 1))


def phone_mess():
    """The mess around Jody, from the earpiece: both recordings looped together, mono, narrow, a bit lower and crushed.
    As long as the call (T.Call .. T.HangUp of the builder); cut off with it."""
    n = int((43.1 - 27.6) * SR)
    x = np.zeros(n)
    # a different speed and start for each: the loops never meet in the same place
    for number, speed, start, gain in ((1, .94, 0, .8), (2, .97, 3.1, 1)):
        raw = subprocess.run(["ffmpeg", "-v", "error", "-i", os.path.join(ROOT, "ArtSource", "Sounds", f"mess_sound{number}.mp3"), "-ac", "1",
                              "-ar", str(SR), "-f", "f32le", "-"], capture_output=True, check=True).stdout
        y = np.frombuffer(raw, np.float32).astype(float)
        y = np.interp(np.arange(0, len(y) - 1, speed), np.arange(len(y)), y)
        y = loop(y / np.sqrt(np.mean(y * y)), .35)
        x += gain * y[(np.arange(n) + int(start * SR)) % len(y)]
    x = band(x, 420, 2900)
    x = np.tanh(x / np.sqrt(np.mean(x * x)) * 1.1)  # the overloaded little speaker
    hold = 5  # about 8.8 kHz, the line
    x = np.repeat(x[::hold], hold)[:n]
    x = band(x, 420, 3000)
    x += band(np.random.default_rng(21).normal(size=n), 500, 3000) * .05
    t = np.arange(n) / SR
    x *= .16 / np.sqrt(np.mean(x * x)) * np.clip(t / .25, 0, 1) * np.clip((t[-1] - t) / .03, 0, 1)
    save("phone_mess", np.clip(x, -.95, .95))


def phone_scream():
    """Somebody screams behind Jody as the line goes dead: the same narrow, crushed line as phone_mess. CallCutsceneBuilder starts it
    SCREAM s before T.HangUp, where the recording is cut off."""
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", os.path.join(ROOT, "ArtSource", "Sounds", "phone_scream_1.mp3"), "-ac", "1",
                          "-ar", str(SR), "-f", "f32le", "-"], capture_output=True, check=True).stdout
    x = np.frombuffer(raw, np.float32).astype(float)[:int(SCREAM * SR)]
    x = band(x, 450, 2600)
    x = np.tanh(x / np.sqrt(np.mean(x * x)) * .9)
    x = band(np.repeat(x[::5], 5)[:len(x)], 420, 2800)
    t = np.arange(len(x)) / SR
    x *= .16 / np.sqrt(np.mean(x * x)) * np.clip(t / .5, 0, 1) * np.clip((t[-1] - t) / .03, 0, 1)
    save("phone_scream", np.clip(x, -.95, .95))


def engine(seconds, rpm, load_):
    """An old V8: firing pulses, uneven, through the body and the exhaust. rpm and load_ are curves over 0..1."""
    r = np.random.default_rng(8)
    n = int(seconds * SR)
    k = np.linspace(0, 1, n)
    turns = np.cumsum(rpm(k) / 60 / SR)
    fire = np.mod(turns * 4, 1)
    cylinder = np.floor(turns * 4).astype(int) % 8
    strength = np.array([1, .82, .95, .7, 1, .88, .76, .97])[cylinder]
    pulse = np.exp(-fire * 5) * strength
    x = band(pulse - pulse.mean(), 38, 420) * 1.5 + band(pulse * r.normal(size=n), 180, 1900) * .35 * load_(k) + band(r.normal(size=n), 60, 700) * .12 * load_(k)
    return np.tanh(x * 1.4) * .6


def pickup():
    r = np.random.default_rng(6)
    n = int(.75 * SR)
    t = np.arange(n) / SR
    crank = band(r.normal(size=n), 140, 1500) * (.35 + .65 * (np.mod(t * 8.5, 1) < .5)) * .9 + np.sin(2 * np.pi * 92 * t) * .12
    run = engine(3.3, lambda k: 750 + 950 * np.exp(-((k - .1) / .07) ** 2) + 900 * np.clip((k - .3) * 2, 0, 1), lambda k: .5 + k)
    n2 = int(.15 * SR)
    run[:n2] *= np.linspace(0, 1, n2)
    x = np.concatenate([crank * np.clip((t[-1] - t) / .1, 0, 1), run])
    save("pickup_start", x * np.clip((len(x) - np.arange(len(x))) / SR / .3, 0, 1) * .7)
    run = engine(8., lambda k: 900 + 2100 * np.clip(k * 3.2, 0, 1) - 1000 * np.clip((k - .33) * 40, 0, 1) + 1500 * np.clip((k - .34) * 1.6, 0, 1), lambda k: 1.3 - .5 * k)
    k = np.linspace(0, 1, len(run))
    far = band(run, 40, 260)
    save("pickup_leave", (run * (1 - k) ** 2 + far * k * (1 - k)) * np.clip(k / .02, 0, 1) * np.clip((1 - k) / .2, 0, 1))


def crunch():
    """A wooden post breaks under a wheel: a crack, splinters, the board on the ground."""
    r = np.random.default_rng(12)
    n = int(1.5 * SR)
    out = np.zeros(n)
    for at, f, gain, decay in ((0, 900, 1., 38), (.035, 1500, .7, 60), (.11, 620, .9, 34), (.19, 1900, .4, 70), (.27, 1150, .55, 55),
                               (.42, 260, .9, 22), (.5, 480, .5, 30), (.66, 1700, .22, 80), (.8, 1300, .16, 80)):
        m = n - int(at * SR)
        t = np.arange(m) / SR
        hit = band(r.normal(size=m), f * .5, f * 2) * 1.4 + np.sin(2 * np.pi * f * .6 * t) * .35
        out[-m:] += hit * np.exp(-t * decay) * gain
    save("sign_crunch", np.tanh(out * 1.6) * .8)


def blows(seconds, seed, every):
    """Fists on planks nailed over a door: a dull knock, the boards rattle after it."""
    r = np.random.default_rng(seed)
    n = int(seconds * SR)
    out = np.zeros(n + SR)
    at = .1
    while at < seconds - .4:
        m = int(.45 * SR)
        t = np.arange(m) / SR
        f = r.uniform(85, 150)
        hit = np.sin(2 * np.pi * f * t * (1 - .25 * t)) * np.exp(-t * 19) + band(r.normal(size=m), 250, 1500) * np.exp(-t * 48) * 1.6
        rattle = band(r.normal(size=m), 700, 3200) * (np.sin(2 * np.pi * r.uniform(24, 38) * t) > .3) * np.exp(-t * 13) * .35
        a = int(at * SR)
        out[a:a + m] += (hit + rattle) * r.uniform(.45, 1)
        at += r.exponential(every) + .06
    return out[:n]


def diner():
    """The crowd at the boarded door, as long as the film (T.Finish of DinerCutsceneBuilder), and the same blows from nearby."""
    r = np.random.default_rng(31)
    seconds = 20.6
    n = int(seconds * SR)
    moans = np.zeros(n + 6 * SR)
    for name in ("zombie_dead1", "zombie_dead2"):
        raw = subprocess.run(["ffmpeg", "-v", "error", "-i", os.path.join(ROOT, "ArtSource", "Sounds", name + ".mp3"), "-ac", "1",
                              "-ar", str(SR), "-f", "f32le", "-"], capture_output=True, check=True).stdout
        x = np.frombuffer(raw, np.float32).astype(float)
        x /= np.sqrt(np.mean(x * x))
        for at in np.arange(r.uniform(0, 1), seconds - 1, 1.15):
            speed = r.uniform(.55, .82)  # low and slow
            y = np.interp(np.arange(0, len(x) - 1, speed), np.arange(len(x)), x)[:5 * SR]
            edge = min(len(y) // 3, int(.3 * SR))
            y[:edge] *= np.linspace(0, 1, edge)
            y[-edge:] *= np.linspace(1, 0, edge)
            a = int((at + r.uniform(0, .5)) * SR)
            moans[a:a + len(y)] += y[:len(moans) - a] * r.uniform(.4, 1)
    x = band(moans[:n], 90, 1700) * .07 + band(blows(seconds, 32, .22), 50, 900) * .5
    t = np.arange(n) / SR
    save("diner_crowd", np.tanh(x * np.clip(t / 1.5, 0, 1) * np.clip((t[-1] - t) / .3, 0, 1) * 1.2) * .8)
    x = blows(3.6, 33, .16)
    t = np.arange(len(x)) / SR
    save("diner_boards", np.tanh(x * 1.1) * .7 * np.clip((t[-1] - t) / .1, 0, 1))
    sound("diner_thriller", os.path.join("..", "Sounds", "dinery_thrilling_sound_1"), .12)


if __name__ == "__main__":
    os.makedirs(TEX, exist_ok=True)
    os.makedirs(SND, exist_ok=True)
    for k, v in PICTURES.items():
        picture(k, v)
    for k, (src, rms) in SOUNDS.items():
        sound(k, src, rms)
    static()
    crickets()
    panelling()
    trailer()
    cell_phone()
    pizza()
    wok()
    sound("thriller", os.path.join("..", "Sounds", "intro_thrilling_sound_1"), .12)
    signs()
    phone()
    hum()
    phone_mess()
    phone_scream()
    pickup()
    crunch()
    diner()
