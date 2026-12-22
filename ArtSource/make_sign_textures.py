"""Textures of signs (Pillow, Arial Bold). Usage: py ArtSource/make_sign_textures.py
- Assets/Textures/Sign_Yield.png, 256 px: the American YIELD (MUTCD R1-2) of the level "Колонна". RoadChapter.YieldSign cuts
  the triangle out of it: the upper edge of the picture = the upper edge of the sign.
- Assets/Textures/Door_Signs.png, 256 px: lit signs over the sealed doors of the sewage plant, EXIT above ENTRANCE.
"""
import os

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
S, RED, WHITE = 1024, (178, 24, 34), (236, 236, 232)
BORDER = 0.1  # of the side

image = Image.new("RGB", (S, S), RED)
draw = ImageDraw.Draw(image)
height = 3 ** 0.5 / 2
inner = height - 3 * BORDER
half = inner / 3 ** 0.5
draw.polygon([((0.5 - half) * S, BORDER * S), ((0.5 + half) * S, BORDER * S), (0.5 * S, (BORDER + inner) * S)], fill=WHITE)
font = ImageFont.truetype("arialbd.ttf", 200)
box = font.getbbox("YIELD")
word = Image.new("L", (box[2] - box[0], box[3] - box[1]), 0)
ImageDraw.Draw(word).text((-box[0], -box[1]), "YIELD", font=font, fill=255)
word = word.resize((int(0.36 * S), int(0.11 * S)), Image.LANCZOS)
image.paste(RED, (S // 2 - word.width // 2, int(0.13 * S)), word)
image.resize((256, 256), Image.LANCZOS).save(os.path.join(ROOT, "Assets", "Textures", "Sign_Yield.png"))

doors = Image.new("RGB", (512, 512))
draw = ImageDraw.Draw(doors)
for top, text, back in ((0, "EXIT", (12, 120, 62)), (256, "ENTRANCE", (150, 28, 24))):
    draw.rectangle((0, top, 512, top + 256), fill=back)
    draw.rectangle((14, top + 22, 497, top + 233), outline=(240, 244, 236), width=8)
    box = font.getbbox(text)
    word = Image.new("L", (box[2] - box[0], box[3] - box[1]), 0)
    ImageDraw.Draw(word).text((-box[0], -box[1]), text, font=font, fill=255)
    word = word.resize((300 if text == "EXIT" else 430, 140), Image.LANCZOS)
    doors.paste((240, 244, 236), (256 - word.width // 2, top + 58), word)
doors.resize((256, 256), Image.LANCZOS).save(os.path.join(ROOT, "Assets", "Textures", "Door_Signs.png"))
