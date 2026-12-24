# Шаги игрока и бег зомби (Footsteps)

Обновлено 24 декабря 2026. Слуховую проверку на телефоне см. в разделе «Проверить».

## Шаги игрока — `FootstepSystem`

- Шаг считается по **пройденному расстоянию**, а не по событиям анимации: длина шага от `StrideAtWalk` до
  `StrideAtRun` по скорости (`PlayerConfig.Speed` = бег), ± `StrideJitter`. Первый шаг после остановки — через 0.6
  шага. Ниже `MinSpeed` шагов нет (скольжение по льду по инерции тоже даёт шаги только пока есть скорость).
- Против «штамповки»: клип поверхности не из двух последних, высота ±`PitchJitter`, громкость ±`VolumeJitter`,
  левая/правая нога — два 2D `AudioSource` с панорамой ±`FootPan`; при ходьбе тише (`WalkVolume`).
- Поверхность определяется **только в кадр шага**, по порядку:
  1. `ModifierZone.FootstepSurface` под ногами: `IceRink` → Ice, `ShallowWater` → Water, `BloodPoolZone` → Blood, `MoldTrail` → Mud, `SewerHatch` → Metal,
     `Hedge` → Grass, `OilSlick` → Oil (с `TractionModifier`, т.е. ледяная лужа Cold Storage → Ice).
  2. Запечённая карта `FootstepSurfaceMap` (самая высокая поверхность в окне ноги −1.5 … +0.5 м среди карт).
  3. `FootstepSettings.DefaultSurface` (Concrete).
- У Mud собственный клип. Если он не настроен, используется вода ниже и тише; Ice без своих клипов падает на Concrete.

## Карта поверхностей — `FootstepSurfaceMap` + `FootstepSurfaceBaker`

**Tools ▸ Crowds ▸ Level Tools ▸ Bake Footstep Surfaces**: для каждого префаба `Assets/_Prefabs/Levels/*.prefab` растеризует сверху
вниз «полы» (грани с |normal.y| ≥ 0.5) всех мешей, чей материал распознан `FootstepSurfaces.Classify` (по имени:
asphalt/concrete/sidewalk/… → Concrete, но с префиксом `Mall_`/`Cold_`/`Level_`/`Tutorial`/`Surface_` → Tile (эхо зала);
tile → Tile; grass/lawn/soil → Grass; gravel/dirt/warningtrack/chalk → Gravel; wood/deck/porch/pallet → Wood;
ice/frost/glaze → Ice; water/sludge → Water; oil → Oil, blood → Blood, mud/mold → Mud, metal_floor/catwalk/manhole → Metal; `Veh_*` никогда). Сетка 0.5 м, побеждает самая высокая
распознанная грань в ячейке; хранится `byte` поверхности + высота в см. Одна карта на каждый `FloorSector` (в его
локальных координатах — едет вместе с сектором Infinite Scroll) + одна на корне уровня для остального.
Визуальные меши без коллайдеров (газоны/дорога пригорода) тоже учитываются. Цена в рантайме: проверка границ и чтение
массива раз в шаг. **Перезапекать после правки геометрии уровня** (или перед сборкой).

## Бег зомби — `CrowdRunAudioSystem`

Звуков на каждого моба нет. Каждые `ScanInterval` (0.15 с) проход по мобам (`MobComponent` + `MoveComponent`, без
`MoldBlobConfig`): вес = близость (1 до `NearRadius`, плавно 0 к `FarRadius`) × скорость моба / `ReferenceSpeed`
(0.35…1.5). Две петли (2D):
- **одиночный бегун** (`zombie_run_loop`, из `0deb38….mp3`): полная громкость при весе `RunnerFull`, гаснет на 75 % под толпой;
- **топот толпы** (`crowd_run_loop`, из `bd1ff….mp3`): от `CrowdFrom` до `CrowdFull`, большая толпа чуть ниже по тону.
Панорама — в сторону, откуда идут мобы (проекция на `camera.right`). Громкость скользит между сканами; петля
останавливается при тишине (стартует с случайного места), гаснет на паузе/картах перков (`IsWorldFrozen`) и после смерти.

**Тяжёлые шаги.** Мобы с `MobConfig.HeavyStride` > 0 (толстяки: 1.25 м) топают поштучно, чтобы их было слышно и
когда их мало (петли толпы на 1–2 моба почти молчат). Скан держит `HeavyVoices` (2) ближайших в `HeavyRadius`
(15 м); каждый кадр копится пройденный ими путь, каждые `HeavyStride` метров — удар: клип из бетонного набора
шагов игрока (без повтора подряд), тон `HeavyPitch` (0.55) ±6 %, громкость `HeavyVolume` × близость ×
(1 − `HeavyCrowdDuck` × уровень топота толпы), панорама по `camera.right`; 3 2D-источника по кругу.
Моб со своими записями (`MobConfig.HeavySteps`, босс трейлер-парка: 8 шагов из `boss_steps.mp3`) топает ими: свой тон, громкость до 1,
не чаще раза в 0.27 с (на таране он проходит шаг 9 раз в секунду).

**Снег.** Если под игроком `FootstepSurface.Snow`, вместо петли одиночного бегуна поштучно слышны шаги `SnowVoices` (3)
ближайших зомби (тот же механизм, клипы `SnowSteps`, шаг `SnowStride`, `SnowStepVolume`), а топот толпы — петля
`SnowCrowdLoop`. Клипы: `ArtSource/make_winter_sounds.py` (игрок — `step_snow_*` из slow-записи, зомби — `mob_snow_*` и
`crowd_snow_loop` из fast-записи).

## Звуки

`ArtSource/make_footstep_sounds.py` (ffmpeg + numpy) из `ArtSource/Sounds`: шаги из записей с несколькими шагами
нарезаются по атакам (concrete 10, tile 8 c хвостом эха, grass 8), одиночные шаги дают варианты по высоте/эквалайзеру
(gravel ← snow-step, wood ← heels, water ← swamp mud, по 4), ice = concrete выше и без низа (6). Пик −6 dBFS,
громкости выравниваются в `FootstepSoundSetup.Mix`. Петли — ровная середина записи с equal-power кроссфейдом шва.
Для травы и воды вместо прежних записей выбраны `step_*_approved.wav`. Такие же одиночные клипы используются для крови, масла, грязи и металла. Вариативность дают высота, панорама и громкость в FootstepSystem.

Импорт (`FootstepSoundSetup : AssetPostprocessor`): шаги — mono ADPCM, Decompress On Load; петли — mono Vorbis 0.5,
Compressed In Memory. `FootstepSoundSetup.Setup` (без пункта меню) раскладывает клипы в `SoundHolder` (`_footsteps`,
`_crowdRun`); там же все настройки.

## Файлы

| Файл | Что |
|---|---|
| `_Scripts/Audio/FootstepSurface.cs` | `FootstepSurface`, классификатор материалов |
| `_Scripts/Audio/FootstepSurfaceMap.cs` | запечённая сетка, `Active`, `TryGet` |
| `_Scripts/SO/SoundHolder.cs` | `FootstepSettings`, `FootstepSurfaceSet`, `CrowdRunSettings` |
| `_Scripts/ECS/FootstepSystem.cs`, `CrowdRunAudioSystem.cs` | после `PlayerAnimationSystem` |
| `_Scripts/ModifierZone.cs` (+ подклассы) | `virtual FootstepSurface` |
| `_Scripts/Editor/Audio/FootstepSoundSetup.cs`, `FootstepSurfaceBaker.cs` | импорт, настройка, запекание; batch: `-executeMethod Crowds.EditorTools.FootstepSoundSetup.SetupFromCommandLine` (импорт + setup + bake + Build Perks) |

## Проверить / дальше

- Баланс громкостей на телефоне (шаги не должны спорить со стрельбой; толпа — фон).
- Шаги мобов поштучно не делаются намеренно (производительность); при желании можно добавить 1–2 one-shot шага
  ближайшего моба через `SfxPlayer`.
- Металл (люки, решётки) пока = Concrete.

## Шаги босса по анимации (`StepTrack`)

У моба со своими записями шагов (`MobConfig._heavySteps`) и компонентом `StepTrack` на префабе звук играет в момент касания земли, а не по
таймеру или пройденному пути. Моменты касания для каждого состояния аниматора запекает `StepTrackBaker.Bake` (редактор, нижняя вершина
ступни по кадрам клипа); для Большого Боба это часть **Content ▸ Build Trailer Park Boss**. Сменили клип ходьбы или бега — запечь заново.
Такие шаги слышны в 1,6 раза дальше `HeavyRadius`.
