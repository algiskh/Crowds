# Плесневый ком (Mold Blob)

Статус: **v1 для теста** (2026-12-06), в Play mode пока не проверялся.

Нечеловекоподобный моб без скелета и Animator: бугристый шар плесени с мусором (крышка от банки, кусок шланга,
бледные пятна плесени). Катится к игроку, оставляет липкий ядовитый след, при смерти делится.

## Поведение

| | MoldBlob (большой) | MoldBlobSmall (малый) |
|---|---|---|
| HP / скорость / урон | 240 / 2.2 / 12 | 70 / 3.4 / 6 |
| Масштаб (радиус шара 0.55 × scale) | 1.3 (Ø ≈ 1.4 м) | 0.65 (Ø ≈ 0.7 м) |
| Смерть | 2 малых кома вылетают из трупа веером (`SplitCount`, `SplitSpread` 1.2 м за 0.4 с с подскоком 0.5 м) | лопается облаком газа (та же зона следа, R 1.6 м, 3 с) |
| Лут | патроны 10 (35 %), аптечка 15 (8 %), граната (5 %) | патроны 5 (15 %) |

- **След** (`MoldTrail`, ModifierZone, только игрок): `SpeedMoldSlime` 0.7 + яд `DamageMoldSpores` 1 HP / 0.6 с
  (эффект `toxicDamage`). Лужа каждые 0.55 с движения, живёт 3.5 с: вырастает, держится, усыхает. Пока ком стоит
  (грызёт игрока), лужи не кладутся.
- **Анимация** (`MoldBlobSystem`): `Ball` катится на пройденное расстояние (ось ⟂ движению), `Body` сжимается
  и растягивается раз на `Stride` метров (низ остаётся на полу), стоя — медленная пульсация. Тени нет (BlobShadow).
- Эффект смерти `zombie_dead_poison`.
- **Звук** хлюпанья `blob_squelch` (`ArtSource/Sounds/blob_sound.mp3` → `Assets/_Sounds/blob_squelch.mp3`, SoundHolder):
  пока ком катится — раз в длину клипа + `SoundGap` (0.5–2.5 с), и один при смерти. Через `SfxPlayer` (кластеризация),
  громкость `SoundVolume` 0.55, линейное затухание 4–30 м; одновременно не больше 3 хлюпаний на всех.
- **Появление**: новый ком (кусок от деления, кровяной блоб из лужи) за 0.5 с вырастает из 20 % размера. Куски
  деления рождаются в точке смерти и вылетают наружу (`MoldBlobComponent.Eject`, по навмешу).
- Анимация, след и высыхание луж идут по игровому времени (`GameDeltaTime`): на паузе всё стоит.

## Кровяной блоб (BloodBlob)

Тот же код (`MoldBlobConfig`), свой вид: кроваво-красный, тёмные сгустки вместо плесени, кусок мяса и кость вместо
крышки и шланга. След красный, `BloodTrail` — только замедление `SpeedBloodSlime` 0.75, без яда и токсичного эффекта.
BloodBlob 200 HP / 2.4 / 10 → 2 × BloodBlobSmall 60 HP / 3.6 / 5, малый «лопается» красной лужей R 1.2 м.

Спавнов на уровнях нет — он **рождается из кровавой лужи** (Docs/BloodPoolFeature.md): выросшая лужа (`Grow` = 1)
считает запросы кровавых декалей, попавшие на неё (`BloodPool.Fed`, в пределах `BlobFeedZone` 1.1 × радиус, а не только
проглоченные внутри `NoDecalZone`); на `BlobFeedCount` (20) из центра поднимается
`BloodPoolSettings.Blob` (эффект `blood`), лужа отдаёт кровь (`Stains × BlobKeep` 0.55) и сжимается
(`BlobShrinkSpeed` 0.8 м/с). Не больше `BlobsPerPool` (3) блобов на лужу за матч. Корень лужи висит на высоте
пятен (декали ставятся на высоте пули и проецируются вниз, до ~2 м), поэтому точка рождения ищется на навмеше под ним;
нет навмеша — попытка на следующей капле (warning `[BloodPool]`). В редакторе каждые 5 капель лог `fed N/20`. Работает везде, где есть лужи
(`LevelConfig.AllowBloodPools`). **Tools ▸ Crowds ▸ Content ▸ Build Blood Blob** собирает его и прописывает в BloodPoolSettings.

## Стрельба по низким целям

Пули летят на высоте ствола и проходили над малыми комами. Теперь (`WeaponFireSystem.AimAtLowTarget`, только игрок):
цель — моб автоприцела, а без него моб под курсором (SphereCast 0.3 м по маске мобов, ближайший коллайдер с `Mob`).
Если её коллайдер целиком ниже ствола, она не ближе 0.6 м и в пределах 20° от линии ствола, выстрел наклоняется
вниз через центр цели (направление по горизонтали не меняется). Такая пуля (`HitsFloor`, `FloorY` = высота ног
игрока) проверяется протяжкой SphereCast по пути кадра и при промахе гаснет на полу с искрой `wall_spark`, как о стену
(`BulletOverlapSystem`). Высокие мобы и обычные выстрелы не затронуты; пули мобов тоже.

## Спавны

- **Dinery**: все 10 дверей, где есть SlowStrong; со стадии 2 (кулдаун 18 → 14 → 12 → 10 → 9 → 7 с, вес 0.5).
- **Night Street**: люки (ToxicPoint) в бесконечной стадии level9 (вес 0.6, 10 с).
- Вписаны и в `DineryLevelBuilder.Mobs()` / `NightScrollLevelBuilder.HatchMobs`, так что пересборка уровней их сохранит.

## Файлы

| Файл | Что |
|---|---|
| `_Scripts/SO/MoldBlobConfig.cs` | `MobConfig` + тело (радиус, wobble, stride), след, деление / газ |
| `_Scripts/MoldTrail.cs` | круглая ModifierZone радиуса 1 в локальных единицах (радиус = scale), модификаторы по умолчанию |
| `_Scripts/ECS/MoldBlobSystem.cs` | после `DamageSystem`: деление/газ по `MoldSplitRequestComponent`, анимация, пул луж (`MoldTrails` в сцене) |
| `ECS/Components.cs` | `MoldBlobComponent` (добавляет `MobSpawnSystem.CreateMob`), `MoldSplitRequestComponent` (создаёт `DamageSystem` при смерти) |
| `BloodPoolSettings.cs` / `BloodPool.cs` / `ECS/BloodPoolSystem.cs` | `Blob`, `BlobFeedCount`, `BlobsPerPool`, `BlobKeep`, `BlobShrinkSpeed`, `BlobEffectId`; `Fed`/`Blobs` у лужи; `SpawnBlob` в `FeedPools`, сжатие в `UpdatePools` |
| `ECS/WeaponFireSystem.cs`, `ECS/BulletSystem.cs`, `ECS/BulletOverlapSystem.cs` | наклон выстрела по низкой цели, `HitsFloor`/`FloorY` в `RequestSpawnBulletComponent`/`BulletComponent`, протяжка и удар об пол |
| `_Scripts/Editor/MoldBlobBuilder.cs` | **Tools ▸ Crowds ▸ Content ▸ Build Mold Blob** / **Build Blood Blob** (варианты `Mold` / `Blood`), импорт звука; меш (icosphere + шум, детали на поверхности, `PartsMerger`), текстуры/материалы в `Assets/Model/MoldBlob`, `MoldTrail.prefab`, `MoldBlob.prefab` (из `Mob.prefab`: модель и капсула удалены, SphereCollider, `Body ▸ Ball`), конфиги, MobConfigHolder, спавны. Идемпотентен |

Один префаб на оба конфига (пул по id конфига, размер — `MobConfig.Scale`).

## Дальше

- Отдельный эффект газового облака (сейчас только лужа + стандартный эффект смерти).
- Infinite Scroll (`Level_01`) из люков — если зайдёт.
