# Закусочная

Четвёртый уровень кампании, сразу за «Коротким путём». Та же закусочная, что в выживании (`Docs/DineryLevelFeature.md`), но ночью, на парковке 108 × 72 м и забаррикадированная изнутри. Перед уровнем идёт интро (`Docs/CutsceneFeature.md` ▸ Diner intro). После уровня, перед «Запертой дверью», идёт К2 «Ночная смена» (там же ▸ Night shift).

| | |
|---|---|
| Сборка | **Tools ▸ Crowds ▸ Levels ▸ Build Diner (Campaign)** (`DineryLevelBuilder.Story.cs`, `partial`; общие части в `DineryLevelBuilder.cs`). В конце пересобирает сцену интро: она стоит на префабе уровня |
| Запуск | **Levels ▸ Play Diner (Campaign)**, без меню и интро |
| Префаб / конфиг / определение | `Level_00_Diner.prefab` / `Configs/Level_Diner.asset` / `Definitions/Level_Diner.asset` |

`BuildStory` временно меняет `Name`, `LotX`, `LotZ`; по `Name == StoryName` общий код ставит меньше рядов машин, двери отдельными створками и разбитое окно.

## Ход

Игрок начинает в (25.5, 0) с дробовиком (`LevelConfig._startGun`, `_startGunAmmo` 30). Этапы:

| Этап | Мобы | Что появляется |
|---|---|---|
| 1 (tutorial) | толпа у дверей (15) + Slow 8, Fast 3 | реплика «Похоже, выжившие забаррикадировались внутри. Надо избавиться от зомбаков» |
| 2 (level1) | Slow 18, Fast 9, SlowStrong 2 | 12 калибр, аптечка |
| 3 (level2) | Slow 16, Fast 14, Fatman 2 | **AR** с патронами у патрульной машины (ждёт до 5-й волны), стрелка |
| 4 (level3) | Slow 12, Fast 22, Fatman 2, BloodBlob 2 | патроны, граната; с этой волны сгустки встают и из луж крови |
| 5 (level4) | Slow 10, Fast 34, SlowStrong 3, Fatman 3, BloodBlob 4 | патроны, аптечка, граната, щит |
| 6 (level5) | нет | подойти к дверям: «Свет горит. Значит, она там» |

Мобы выходят из 10 проездов в ограде. Из дверей закусочной никто не выходит: внутри люди. Оружие из мобов не падает.

## Толпа у дверей

`WaitingCrowd` (на `Mission/CrowdAtTheDoor`): дети = места, имя = id моба, взгляд = forward; первые `_beating` бьют в дверь. `WaitingCrowdSystem` (перед `FeastSystem`) создаёт мобов в начале этапа `_onStage` и держит, пока не закончится диалог этапа (`MissionComponent.DialoguePending`), кого-то не ранят или игрок не подойдёт на `_noticeDistance`. Дальше это обычные мобы, сверх квоты волны. Расстановка `StoryCrowd` общая для уровня и интро.

## Сгустки крови

`LevelConfig._allowBloodBlobs` и `_bloodBlobsFrom` (первый этап, с которого лужи их рожают; `BloodBlobsAt`). На «Коротком пути» выключены, здесь с 4-й волны.

## Не проверено

Баланс волн живой игрой и частота кадров на телефоне.

## Окна, двери, реквизит

- Вывески, тент, постер и стойка 24/7 общие с выживанием: `Docs/DineryLevelFeature.md` ▸ Diner, задача `Docs/tasks/T-011.md`.
- Досок на окнах и дверях нет. Одно переднее окно (`BrokenWindowZ`, z = −3.125) выбито: в раме зубья стекла (`Dinery_window_broken`), изнутри его
  закрывает столешница без ножки (`DinerProps.BrokenWindow`; в К2 видно, что её подпирают ящики и коробки), осколки снаружи на асфальте и цоколе (`StoryShards`, `StoryGlass`). То же окно разбито в К2.
- Стеклянные двери — две створки на петлях (`StoryDoors`, `FrontDoors/Leaf_N`, `Leaf_S`, компонент `DoorLeaf`: так их не сливает
  `LevelRenderOptimizer`, а К2 открывает створку `Leaf_S`). За ними тёмная плоскость: тамбур сплошной. Стекло `Leaf_N` треснуто (`DinerProps.CrackedDoor`), в К2 изнутри тоже.
- `DinerProps` (**Tools ▸ Crowds ▸ Content ▸ Build Diner Props**): текстуры `Assets/Textures/Dinery` (256², `py -I ArtSource/make_dinery_textures.py`
  из `ArtSource/Textures/Dinery`; там же рисуется `Dinery_window_broken`), материалы `Assets/_Materials/Diner` (винил диванов с нормалями `Dinery_Sofa_1_Normal`, дерматин сидений и краёв спинок `Dinery_Sofa_2`, пластик столов,
  декали стекла и битых тарелок), префабы `_Prefabs/Props/Diner`: `Mug` (атлас `Dinery_mug`), `Plate`, `PlateHalf`. Кружка стоит и в К1.
- Выходы с парковки — простые проёмы в шумозащитной стене: `VenueKit.MobDoor(..., frame: null)` без рамы, без жёлтой штриховки.
- Кровь у входа (`StoryBlood`) сдвинута с прохода к двери: в К2 Рэй подходит к ней.
