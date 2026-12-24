# Roof sign of the tyre shop on the level "Пит-стоп" → Assets/Textures/Pit_Stop_Sign.png (1024 × 256). Run from the repo root.
from PIL import Image, ImageDraw, ImageFont
W, H, S = 1024, 256, 2
im = Image.new('RGB', (W * S, H * S), (196, 26, 20))
d = ImageDraw.Draw(im)
def rect(x0, y0, x1, y1, c):
    d.rectangle([x0 * S, y0 * S, x1 * S - 1, y1 * S - 1], fill=c)
rect(0, 0, W, 10, (238, 232, 214)); rect(0, H - 10, W, H, (238, 232, 214))
c = 32
for y in range(5):                                   # a flag at both ends
    for x in range(4):
        col = (18, 18, 20) if (x + y) % 2 else (240, 236, 224)
        rect(x * c, 48 + y * c, x * c + c, 48 + y * c + c, col)
        rect(W - 4 * c + x * c, 48 + y * c, W - 4 * c + x * c + c, 48 + y * c + c, col)
font = ImageFont.truetype('Assets/Fonts/Neon/Unbounded-ExtraBold.ttf', 116 * S)
box = d.textbbox((0, 0), 'PIT STOP', font=font)
k = min(1.0, (W - 8 * c - 40) * S / (box[2] - box[0]))
font = ImageFont.truetype('Assets/Fonts/Neon/Unbounded-ExtraBold.ttf', int(116 * S * k))
box = d.textbbox((0, 0), 'PIT STOP', font=font)
x, y = (W * S - box[0] - box[2]) / 2, 104 * S - (box[1] + box[3]) / 2
d.text((x + 5 * S, y + 6 * S), 'PIT STOP', font=font, fill=(70, 8, 6))
d.text((x, y), 'PIT STOP', font=font, fill=(255, 246, 222))
small = ImageFont.truetype('Assets/Fonts/Neon/Unbounded-ExtraBold.ttf', 34 * S)
d.text((W * S / 2, 206 * S), 'TIRES  •  OIL  •  BRAKES', font=small, fill=(255, 205, 70), anchor='mm')
im.resize((W, H), Image.LANCZOS).save('Assets/Textures/Pit_Stop_Sign.png')
