# Вывеска ледовой арены: промпт

Вывеска видна в последнем кадре «Счётчика» (41-й час) через лобовое стекло. Готовые картинки уже стоят (2026-12-20), промпт оставлен на случай замены.

**Куда положить:** `Assets/Textures/Cutscene/MappleArena_Sign.png` поверх заглушки, формат 3:2 (1536×1024). Сцену пересобирать не нужно:
материал ссылается на этот файл. Скрипт `ArtSource/make_counter_media.py` готовую картинку не перезаписывает.

**Референс героини:** `Docs/Story/Refs/Cheerleader_sheet.jpg`, приложить к запросу, чтобы совпали волосы и форма.

## Промпт

```
Flat, straight-on front view of a printed sign panel for a small-town American ice rink, early-2000s local-business design, landscape 3:2. The artwork fills the whole frame edge to edge: no posts, no building, no sky, no perspective, no shadow around it.

Background: deep navy blue fading to icy light blue, faint skate scratches and cartoon snowflakes, a diagonal red swoosh behind the picture, a thin red and white double border with rounded corners.

Left two thirds: big lettering in chunky bold italic block capitals, white with a soft chrome bevel, thick navy outline and red drop shadow, the cheap desktop-publishing look of 2002. Exact text, three lines:
"WELCOME TO" (smaller, white)
"MAPPLEARENA" (the largest, yellow-gold)
and on a solid red strip along the bottom: "HOME OF MAPPLE APES TEAM" (white, easy to read).

Right third: a cheerful adult cheerleader, shown from the waist up, friendly wide smile, blonde ponytail with a dark green bow, sporty dark green and white sleeveless cheer uniform with chevron stripes, one white pom-pom raised high, the other at her hip. Retouched studio photo cut out with a thin white outline, as on local billboards of that time. Behind her shoulder a small round team badge: a grinning cartoon ape in a hockey helmet holding a stick, with a red maple leaf.

Condition: printed vinyl that has been outdoors for years, slightly sun-faded colours, light dirt along the lower edge, a few fine scratches, one corner a little peeled. Even flat lighting, no glare, crisp readable text.
```

## Негативный промпт (если генератор его принимает)

```
misspelled text, extra words, phone number, website, logos of real teams or brands, watermark, perspective, 3D scene, posts, sky, frame cropped, blurry letters, modern minimalist design, neon, revealing pose, extra fingers
```

## Советы

- В кадре вывеска небольшая, нижний край близко к красным чёрточкам. Важнее всего крупная строка «MAPPLEARENA».
- Если генератор путает буквы, просите картинку без текста («leave the left two thirds empty»), надпись добавим скриптом.
- Город, арена и команда пишутся одинаково, через две «p»: Mapple, как Mapplberry. Генератор может «исправить» на Maple, проверьте.
