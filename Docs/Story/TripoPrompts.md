# Промпты для Tripo 3D: прототипы персонажей

Внешность и характер: [Characters.md](Characters.md). Требования к моделям: [ModelsNeeded.md](ModelsNeeded.md).
Промпты на английском, так генераторы понимают точнее. Сами промпты ещё не проверены генерацией.

## Порядок работы

1. **Картинка.** В генераторе изображений сделать персонажа в T-позе по промпту «Картинка», приложив рефы стиля.
2. **Ещё три ракурса** той же картинки: слева, сзади, справа (промпт ниже).
3. **Tripo, Multiview to 3D:** загрузить спереди, слева, сзади, справа. Хуже, но быстрее: только вид спереди в Image to 3D. Промпт
   «Текст» нужен для Text to 3D, чтобы быстро посмотреть силуэт.
4. **Скачать GLB** → я превращаю в FBX (`/glb-to-fbx`) → Mixamo.

Через картинку надёжнее, чем сразу текстом: лицо, чёлку и значки сначала утверждаем на рисунке, а не в 3D.

**Настройки Tripo** (названия в разных версиях могут отличаться):

| Настройка | Значение |
|---|---|
| Поза | T-pose |
| Полигоны | низкополигональный режим; Джоди и Хейл 8–10 тыс. треугольников, Боб и Дойл 5 тыс. При четырёхугольной сетке число граней вдвое меньше |
| Текстура | 2048, по возможности без запечённого света |
| Симметрия | для Джоди выключить: у неё косая чёлка |
| Экспорт | GLB |

## Рефы стиля

Сняты с наших моделей. Прикладывать один-два к каждой генерации с пометкой «style reference only».

| Файл | Для чего |
|---|---|
| [Survivor_sheet.jpg](Refs/Survivor_sheet.jpg) | главный реф стиля: рисованная ткань, тонкие тёмные линии, пропорции |
| [Cheerleader_sheet.jpg](Refs/Cheerleader_sheet.jpg) | женские пропорции, лицо, волосы цельными прядями |
| [FastfoodWorker_sheet.jpg](Refs/FastfoodWorker_sheet.jpg) | форма закусочной для Джоди |
| [BobZombie_sheet.jpg](Refs/BobZombie_sheet.jpg) | Боб; отдельные ракурсы `BobZombie_front/left/back/right.png` |
| [SoldierNoHelmet_sheet.jpg](Refs/SoldierNoHelmet_sheet.jpg) | Дойл; отдельные ракурсы `SoldierNoHelmet_*.png` |

![Стиль](Refs/Survivor_sheet.jpg)

## Общие части

**Негативный промпт** (везде один):

```negative
weapon, props in hands, base, pedestal, background, cape, loose hair strands, transparent parts, closed fists, crossed legs, extra fingers, merged fingers, text, logo, blur, harsh shadows, photo, chibi
```

**Три ракурса** (к утверждённой картинке спереди, по одному запросу, меняя `left side`):

```prompt
Same character, exactly the same outfit, colors, proportions and T-pose, orthographic left side view, full body, same height in frame, plain white background, flat even lighting. Do not change any detail.
```

Менять на `back view` и `right side view`. `Left` — левый бок самого персонажа, как в наших рефах.

---

## Джоди (готова, промпт для истории)

**Рефы:** `FastfoodWorker_sheet.jpg` (фартук, рубашка), `Cheerleader_sheet.jpg` (лицо и пропорции), `Survivor_sheet.jpg` (стиль).
Поискать самому: `2007 scene hair side bangs`, `2007 emo fashion striped arm warmers`, `studded belt skinny jeans high top sneakers`. Брать
одежду и причёску, а не лицо конкретного человека.

**Картинка:**

```prompt
Full body character concept of a 23 year old diner waitress with 2007 scene / emo style, strict T-pose, front view, orthographic. Petite, slim, athletic. Choppy shoulder length black hair with long side-swept bangs covering her right eye, two hot pink streaks, hair as solid chunky shapes. Heavy black eyeliner, small lip ring, black choker, smug unimpressed look. Beige short sleeve diner shirt with dark red collar and cuffs, fitted dark red waist apron with round band pins, black and pink striped arm warmers, studded belt, dark skinny jeans, black high top sneakers with white toe caps. Empty open hands, fingers apart. Semi-realistic stylized game character, hand painted texture, thin dark line accents, flat even lighting, plain white background.
```

**Текст:**

```prompt
Young diner waitress, 2007 emo scene girl, T-pose, petite and slim. Black choppy shoulder length hair, long side bangs over one eye, hot pink streaks, solid chunky hair. Heavy eyeliner, choker. Beige short sleeve shirt with dark red collar, dark red waist apron with round pins, black and pink striped arm warmers, studded belt, skinny dark jeans, black high top sneakers. Open hands, fingers apart. Stylized semi-realistic low poly game character, hand painted texture, clean silhouette.
```

**Проверить:** сверху видны чёлка, розовые пряди и полоски; волосы не лежат на плечах одним куском с телом; фартук короткий и прилегает,
иначе порвётся при ходьбе. Кольцо в губе и значки остаются на текстуре. Повязку на голень я добавлю отдельно в Blender.

---

## Хейл (приоритет 1)

**Рефы:** `Survivor_sheet.jpg` (стиль). Поискать самому: `orange flight jacket nylon 2000s`, `tired middle aged scientist glasses`,
`lanyard id badge shirt`.

**Картинка:**

```prompt
Full body character concept of a 48 year old government biologist who just survived a plane crash, strict T-pose, front view, orthographic. Tall, thin, slightly stooped shoulders. Short messy greying hair, stubble, tired frightened eyes, thin rectangular glasses with one cracked lens, small cut on the forehead. Open dirty orange nylon flight jacket over a wrinkled pale blue shirt, loose dark tie, blank white ID badge clipped to the shirt, dark grey trousers with mud and pine needles, brown leather shoes. Dark blood stain on the right side of the shirt and jacket. Empty open hands, fingers apart. Semi-realistic stylized game character, hand painted texture, thin dark line accents, flat even lighting, plain white background.
```

**Текст:**

```prompt
Middle aged male scientist, plane crash survivor, T-pose, tall and thin. Short messy greying hair, stubble, rectangular glasses, tired face. Open dirty orange flight jacket, wrinkled pale blue shirt, loose dark tie, blank ID badge, dark grey trousers with mud, brown leather shoes. Dark stain on the right side of the shirt. Open hands, fingers apart. Stylized semi-realistic low poly game character, hand painted texture, clean silhouette.
```

**Проверить:** очки не слиплись с лицом в маску. Если слиплись, генерировать без очков, я сделаю их отдельно. Куртка распахнута, но
полы прижаты к телу: он сидит всю сцену. Если фильтр ругается на кровь, убрать её из промпта, пятно допишу на текстуре.

---

## Боб живой (приоритет 1)

> **Готово, генерировать не нужно.** Сделана другая модель: клетчатая рубашка, джинсы, рыжая борода (`Assets/Model/BigBob`). Промпт ниже — старый вариант.

**Лучший путь: не генерировать заново, а оживить готового зомби.** Тогда игрок точно узнает его в боссе.

**Рефы:** четыре ракурса `BobZombie_front/left/back/right.png`.

**Правка каждого ракурса** (редактирование картинки):

```prompt
Turn this zombie into a living man, keep exactly the same pose, body shape, camera, scale and tracksuit. Healthy ruddy skin, normal brown eyes, closed grumpy mouth, normal nose, double chin, bald head, thick grey moustache, bushy eyebrows, 58 years old. Make the blue tracksuit clean and intact, no holes, no blood, no dirt. Replace the shoes with brown plaid house slippers. Keep the white stripes. Plain white background, same flat lighting, same painted style.
```

Дальше Multiview to 3D. Кепку не рисовать: наденем готовую `Cap_Trucker`, как у босса.

**Текст** (запасной вариант):

```prompt
Grumpy 58 year old trailer park landlord, T-pose, very large fat man with a big belly. Bald head, thick grey moustache, bushy eyebrows, double chin, ruddy skin. Clean blue tracksuit with white side stripes, zipped jacket, brown plaid house slippers. Open hands, fingers apart. Stylized semi-realistic low poly game character, hand painted texture, clean silhouette.
```

**Проверить:** рядом с `FatmanBoss` силуэт тот же. Усов у зомби сейчас нет: либо дорисую их боссу, либо убрать из промпта.

---

## Дойл (приоритет 2)

Нужна только другая голова: форма, риг и анимации готовы.

**Рефы:** `SoldierNoHelmet_front/left/back/right.png`.

**Правка каждого ракурса:**

```prompt
Keep exactly the same uniform, vest, pose, camera and scale. Change only the head: a tough 38 year old army sergeant, short buzz cut dark hair greying at the temples, thick dark moustache, square jaw, weathered skin, small scar through the left eyebrow, calm stern look. Plain white background, same flat lighting, same painted style.
```

**Текст** (голова отдельно, если правка не получится):

```prompt
Head and neck of a tough 38 year old army sergeant, neutral expression, symmetrical, looking straight forward. Short buzz cut dark hair greying at the temples, thick dark moustache, square jaw, weathered skin, scar through the left eyebrow. Stylized semi-realistic low poly game character, hand painted texture.
```

Голову я пересажу на готовое тело тем же способом, каким сделаны солдаты без каски (`ArtSource/Models/SoldierNoHelmet/build.py`).

---

## Укушенный у колонны (приоритет 2)

**Роль.** Обычный горожанин, укушен, но ещё человек. Выходит к военной колонне с поднятыми руками, и его застреливают. На экране
5–8 секунд, всегда издалека, крупных планов нет.

**ТЗ**

| Что | Требование |
|---|---|
| Кто | мужчина около 45 лет, обычное телосложение, рост 1,78 м, приехал на рыбалку или с дачи |
| Отличие от зомби | здоровая тёплая кожа, прямая осанка, чистая светлая одежда без дыр и грязи. Зомби у нас серые и в тёмном |
| Силуэт | рубашка навыпуск и **шорты**, голые голени: ни у кого из мобов такого быть не должно, проверить по моделям |
| Цвет | горчично-жёлтая рубашка: единственное тёплое пятно рядом с оливковой колонной |
| Повязка | белая, на **левом предплечье**, с небольшим красным пятном. Должна читаться издалека при поднятых руках |
| Полигоны | 1,5–2,5 тыс. треугольников, один меш |
| Текстура | одна 512×512, один материал, без карты нормалей |
| Риг | T-поза, Mixamo, без костей пальцев |
| Анимации | усталая ходьба, руки вверх, падение назад |
| Запас | вариант текстуры с серой кожей: пригодится как новый зомби **[П]** |

**Рефы:** `Survivor_sheet.jpg` (стиль).

**Картинка:**

```prompt
Full body character concept of an ordinary 45 year old American man on a summer fishing trip, strict T-pose, front view, orthographic. Average build, healthy warm skin, short brown hair, worried tired face. Untucked mustard yellow short sleeve button shirt, beige knee length shorts, bare shins, white socks, light brown hiking shoes. Clean white bandage wrapped around his left forearm with a small red spot. Clean intact clothes. Empty open hands. Simple large shapes, few details. Semi-realistic stylized game character, hand painted texture, flat even lighting, plain white background.
```

**Текст:**

```prompt
Ordinary middle aged man, T-pose, average build, healthy skin, short brown hair. Mustard yellow short sleeve shirt worn untucked, beige knee length shorts, bare shins, light brown shoes, white bandage on the left forearm. Open hands. Very low poly stylized game character, simple shapes, hand painted texture, clean silhouette.
```

**Проверить:** левое предплечье — самого персонажа, а не левое на картинке. Повязка не слилась с рукавом. Если фильтр ругается на
красное пятно, убрать его из промпта, допишу на текстуре.

---

## Кого не генерировать

Пит и Линда уже есть. Рэй в игре остаётся прежним, детальная модель для катсцен: [Ray-Tripo.html](Ray-Tripo.html). Людей зачистки в кадре пока нет, ликвидаторы: `Docs/tasks/T-013.md`.

## Приёмка

- T-поза, руки не касаются тела, пальцы раздельно, ноги врозь.
- Один меш, одна текстура, в руках ничего нет.
- Рядом с `Survivor` смотрится как из одной игры: не фотореализм и не мультик.
- Лицо читается крупно: Джоди, Хейл и Боб будут в катсценах.
- На тексте бейджа и значков нет каракулей. Если есть, затру на текстуре.

Готовые GLB класть в `ArtSource/Models/<Имя>/`, утверждённые картинки туда же.
