# The cassette for the speaker "Голос на плёнке": drawn, not rendered. Writes Temp/Avatars/r_tape.png (1024, transparent).
from PIL import Image, ImageDraw
S = 2
im = Image.new('RGBA', (1024 * S, 1024 * S), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
def rr(x0, y0, x1, y1, r, fill):
    d.rounded_rectangle([v * S for v in (x0, y0, x1, y1)], r * S, fill=fill)
def disc(x, y, r, fill):
    d.ellipse([(x - r) * S, (y - r) * S, (x + r) * S, (y + r) * S], fill=fill)
rr(112, 262, 912, 782, 44, (20, 21, 26, 255))
rr(122, 270, 902, 772, 38, (58, 61, 70, 255))
rr(182, 316, 842, 646, 26, (238, 226, 198, 255))            # the label
rr(182, 440, 842, 520, 0, (226, 112, 58, 255))
rr(182, 520, 842, 546, 0, (242, 178, 76, 255))
for y in (362, 398):
    rr(232, y, 792, y + 5, 2, (120, 108, 92, 255))
rr(312, 452, 712, 600, 70, (30, 32, 38, 255))               # the window with the reels
for x, wound in ((392, 62), (632, 46)):
    disc(x, 526, wound, (74, 48, 36, 255))
    disc(x, 526, 36, (232, 232, 226, 255))
    disc(x, 526, 20, (30, 32, 38, 255))
d.polygon([v * S for v in (282, 772, 322, 676, 702, 676, 742, 772)], fill=(40, 42, 50, 255))
for x in (372, 512, 652):
    disc(x, 730, 15, (14, 15, 18, 255))
for x, y in ((154, 302), (870, 302), (154, 740), (870, 740)):
    disc(x, y, 11, (150, 154, 164, 255))
im.resize((1024, 1024), Image.LANCZOS).save('E:/Projects/Crowds/Temp/Avatars/r_tape.png')
