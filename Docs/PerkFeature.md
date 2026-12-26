# Перки забега (Perks)

Статус: **v1, самый простой вариант** (2026-12-06). Статовые перки + регенерация и разовая выдача оружия, каталог из 20 штук, переброс за rewarded-рекламу
(пока заглушка без SDK).

## Идея

В survival (Dinery, Night Street) и на Infinite Scroll (`Level_01`, `SectorMode.Recycling`) при каждой смене стадии
игра встаёт на паузу. Игроку показывают 3 карточки, он выбирает одну. Перк действует до конца забега. Обычные перки
можно брать несколько раз (`MaxStacks`). В кампании и туториалах перков нет.

## Поток

```
DifficultySystem: стадия сменилась (не finish) ─► PerkSystem: очередь +1 (макс. 2), задержка OfferDelay живого времени
      ▼  нет паузы / fail-sequence / InputLock / EndGame, игрок жив
PerkSystem: ролл 3 карточек (вес по редкости, без повторов, только с непустыми стаками)
      ├─► RequestPause(UI) → мир заморожен (как пауза-меню)
      └─► PerkChoiceWindow.Show (карточки + «ПЕРЕБРОСИТЬ» с меткой ADS, `AdsBadge`)
            ├─ переброс ─► RewardedAds.Show("perk_reroll") ─► награда → новый ролл (старые карты исключены, если есть замена)
            └─ клик по карточке ─► Apply: PerkStateComponent.Values[stat] (×Value или +Value), разовые эффекты
                                   ─► RequestUnpause(UI), лог «Улучшение: …», аналитика perk_pick
```

## Файлы

| Файл | Что |
|---|---|
| `_Scripts/SO/PerkConfigHolder.cs` | `PerkStat`, `PerkRarity`, `PerkConfig` (Id, Title, Description, Icon, Rarity, MaxStacks, Stat, Value), холдер с настройками оффера (карт в оффере, веса редкостей, задержка, перебросов за оффер) |
| `_Data/PerkConfigHolder.asset` | каталог; ссылка в `MainHolder._perkConfigHolder` (пусто = перков нет) |
| `_Scripts/Editor/PerkConfigBuilder.cs` | **Tools ▸ Crowds ▸ Content ▸ Build Perks**: создаёт/перезаписывает список перков с иконками и привязывает к MainHolder |
| `_Scripts/ECS/PerkSystem.cs` | `PerkSystem` (перед `PauseMenuSystem`) + `PerkExtensions.GetPerk(stat)` / `MagazineCapacity(gun)` |
| `ECS/Components.cs` | `PerkStateComponent` (singleton, есть только в забеге с перками): `Values[]`, `Stacks`, `Picks` |
| `_Scripts/UI/PerkChoiceWindow.cs` | runtime-окно в стиле Neon: карточки на `NeonButton` (обычные — Secondary/циан, редкие — Accent/розовый), иконка в круглом MPImage, «уровень N / M», навигация геймпадом; появление на unscaled time: затемнение, заголовок, карточки по очереди 0→1 (EaseOutBack), строка переброса; звук `Collect` (как у подбора бонуса); клики первые 0.3 с игнорируются |
| `_Scripts/Ads/RewardedAds.cs` | фасад rewarded-видео + `IRewardedAdsProvider`; без SDK: в редакторе / dev-сборке `StubRewardedAdsProvider` (награда сразу), в release `NoRewardedAdsProvider` (никогда не готов → кнопки переброса нет; `RewardedAds.HasNetwork` = false). Счётчик просмотров в PlayerPrefs `ads.rewarded.views.v1`, события `ad_rewarded_show/result` |

## Стат → потребитель

| Стат | Операция | Где |
|---|---|---|
| MagazineSize | × | `PerkExtensions.MagazineCapacity`: `WeaponReloadSystem`, подбор оружия в `CollisionSystem` (начальное оружие — без перка) |
| ReloadTime | × | `WeaponReloadSystem` (время старта перезарядки, в т.ч. по патрону) |
| FireRate | × | `WeaponFireSystem` (кулдаун / значение) |
| DamageDealt | × | `DamageSystem`: непериодический урон по мобу (пули, гранаты, ближний бой) |
| Pierce | + | `BulletSystem`: `MaxPierce` пуль игрока, кап `GunConfig.MaxPierceCount` |
| MaxHealth | × | разово в `PerkSystem`: максимум растёт, прирост сразу лечится; полоска HP берёт максимум из `HealthComponent` |
| DamageTaken | × | `DamageSystem`: весь урон по игроку (после щита) |
| HealthPickup | × | `CollisionSystem` (аптечки) |
| MoveSpeed | × | `PlayerMovementSystem` (вместе с `SpeedModifier`) |
| PickupRadius | × | `CollisionSystem` (`MainHolder.LootRadius`) |
| AmmoPickup | × | `CollisionSystem` (коробки патронов, округление) |
| BonusDuration | × | `BonusSystem` (Lifetime подобранного бонуса) |
| MeleeDamage | × | `MeleeSpawnSystem` (только удары игрока) |
| Grenades | + | разово в `PerkSystem` (+N гранат, тип по умолчанию, если гранат ещё не было) |
| GrenadeCapacity | по уровню (×2, ×4) | `PerkExtensions.GrenadeCapacity` = `GrenadeConfigHolder.MaxCarried` (3) × стат: `CollisionSystem` — граната на пределе остаётся лежать (разовая строка «Гранат больше не унести»), подбор сверх предела обрезается. Перк `grenadier` (+2 сразу) предел не проверяет |
| Shrapnel | по уровню | `GrenadeThrowSystem` → `GrenadeLauncher` (`extraShrapnel`, пушка `PerkConfigHolder.ShrapnelGun` = SMG) → `ExplosionSystem.SpawnShrapnel`. Пока перк взят, иконки гранаты — «ананас» (`PerkExtensions.ShrapnelGrenadeIcon`): счётчик в HUD (`GrenadeCounter.SetIcon`, `PerkConfigHolder.ShrapnelHudIcon` = серый атлас `Gray_40`, через `UISystem`), новый лут гранат (`LootSystem`, `ShrapnelLootIcon` = белый Pineapple 30°) и лут, уже лежащий на земле в момент выбора (`PerkSystem.RefreshShrapnelIcons`) |
| GrenadePower | по уровню (×) | `GrenadeThrowSystem` → `GrenadeLauncher.Launch(power)`: радиус, макс. и мин. урон гранат игрока × стат; круг прицела броска тоже шире. Гранаты гренадёра не меняются. Визуальный эффект взрыва не масштабируется |
| Dodge | по уровню | `DamageSystem`: после окна неуязвимости бросок шанса; уворот = удар отброшен + зелёная строка «Атака отражена» в логе (`RequestUILogComponent.Color`) |
| Regeneration | по уровню (HP/с) | `PerkSystem.Regenerate` каждый кадр: копит игровое время в `PerkStateComponent.RegenPool`, лечит целыми HP до максимума; любая потеря HP (удар, яд) ставит паузу `PerkConfigHolder.RegenDelayAfterHit` (3 с) |
| BulletFan | по уровню (пуль) | `PerkSystem.BulletFan`: прямой удар по игроку (рост `HealthComponent.HitCounter`, яд не считается) → кольцо пуль `PerkConfigHolder.FanGun` (AR) от высоты дула во все стороны, затем `FanCooldown` (15 с) игрового времени; лог «Веер пуль!», звук выстрела AR |
| PassiveAggression | по уровню (радиус, м) | `PerkSystem.PassiveAggression` раз в `AuraScanInterval` (0.2 с) игрового времени: каждому мобу ближе радиуса (XZ) — `PerkConfigHolder.AuraBurn` (Fire-DoT `DamageAuraBurning`, 4.6 HP раз в 0.5 с, первый тик сразу → Fast 50 HP умирает за 5 с) через `TryApplyModifierComponent` (ModifiersSystem вешает пламя `burnDamage`); пока моб в радиусе, у уже горящего только продлевается `Lifetime` (0.6 с — догорает после выхода). Уровень < `AuraAlwaysFromLevel` (2) — только когда у калибра оружия в руках пустой запас (`AmmoInventoryComponent`) |
| FavoriteWeapon | × (1.1) только для любимого ствола | `PerkSystem.ChooseFavorite`: оружие в руках в момент выбора → `PerkStateComponent.FavoriteGun` (переживает респаун с контрольной точки); оружие других типов, лежащее на земле, исчезает, новое не выпадает (`LootSystem`: `world.IsWeaponAllowed`, мобы / ящики / StageLoot); `PerkExtensions.MagazineCapacity` (магазин ×1.1, но минимум +1 патрон — на дробовике 6 → 7) и `ReloadTimeFactor` (время перезарядки ÷1.1) — только для этого ствола; «Поставки» других стволов после выбора не предлагаются (`PerkSystem.Contradicts`); карточка называет оружие в руках, лог «Улучшение: Любимое оружие — AR» |
| Spread | по уровню (×0.85, ×0.67) | `BulletSystem`: угол разброса (`(1 − GunConfig.Accuracy) × 90°`) × стат, только у выстрелов оружия в руках (`RequestSpawnBulletComponent.PlayerGun`, ставит `WeaponFireSystem`) — каждая дробина дробовика тоже; осколки гранат и веер пуль не меняются |
| WeaponGrant | разово | `PerkSystem.GrantWeapon`: `PerkConfig.Gun` в руки с полным магазином (с учётом перка магазина), перезарядка сбрасывается, в запас калибра `Magazines` × магазин; поля `Gun`/`Magazines` видны в инспекторе только у этого стата |

`PerkConfig.ValuePerLevel` (если задан) — абсолютное значение стата на уровне 1, 2, … вместо правила ×/+ (`Value`).

**Актуальные цифры на карточке:** `PerkConfig.LevelFormat` (`{0}` = значение) + `ValueStyle` (PercentDelta / Percent /
Number / Integer). `PerkConfig.ValueAt(stacks)` считает итог (ValuePerLevel или Value^n / Value·n), `DescribeLevel(taken)`
даёт строку «итог после этого выбора», со 2-го уровня «сейчас → будет»: Регенерация ур. 2 — «0.5 → 1 HP в секунду»,
Длинный магазин ур. 2 — «+25 % → +56 % к магазину». В окне это отдельная строка цвета редкости под описанием
(`PerkChoiceWindow.Card.Value`). Пустой `LevelFormat` (Гренадёр, поставки) — строки нет.

## Каталог v1

| Id | Название | Эффект за стак | Редкость | Стаков |
|---|---|---|---|---|
| `long_mag` | Длинный магазин | магазин ×1.25 | обычн. | 3 |
| `fast_hands` | Быстрые руки | перезарядка ×0.85 | обычн. | 3 |
| `heavy_bullet` | Тяжёлая пуля | урон по мобам ×1.12 | обычн. | 3 |
| `rapid_fire` | Скорострел | скорострельность ×1.1 | обычн. | 3 |
| `piercing` | Бронебойные | +1 пробитие | редк. | 2 |
| `thick_skin` | Толстая кожа | макс. HP ×1.2 + лечение | обычн. | 3 |
| `armor` | Бронежилет | получаемый урон ×0.9 | редк. | 3 |
| `field_medic` | Полевой медик | аптечки ×1.4 | обычн. | 2 |
| `light_step` | Лёгкий шаг | скорость ×1.08 | обычн. | 3 |
| `magnet` | Магнит | радиус подбора ×1.5 | обычн. | 2 |
| `scavenger` | Сборщик гильз | патроны из коробок ×1.3 | обычн. | 2 |
| `energy_drink` | Энергетик | бонусы ×1.5 дольше | обычн. | 2 |
| `heavy_fist` | Тяжёлый кулак | ближний бой ×1.5 | обычн. | 2 |
| `grenadier` | Гренадёр | +2 гранаты сразу | редк. | 5 |
| `grenade_bag` | Подсумок для гранат | запас гранат ×2 / ×4 (3 → 6 → 12) | обычн. | 2 |
| `grenade_power` | Мощные гранаты | урон и радиус взрыва гранат игрока +20 % / +40 % | обычн. | 2 |
| `shrapnel` | Осколочные гранаты | взрыв гранаты игрока выпускает 5 / 10 пуль SMG во все стороны | редк. | 2 |
| `dodge` | Уворот | шанс отразить атаку 5 % / 10 % / 20 % (DoT не считается атакой) | редк. | 3 |
| `regeneration` | Регенерация | 0.5 / 1 / 2 HP в секунду, если 3 с не получать урон (при 100 HP: полное лечение за 200 / 100 / 50 с) | редк. | 3 |
| `bullet_fan` | Веер пуль | при ударе по игроку кольцо из 24 / 40 пуль AR во все стороны, не чаще раза в 15 с | редк. | 2 |
| `passive_aggression` | Пассивная агрессия | враги в радиусе 3 м горят, пока к оружию в руках нет запаса патронов; 2-й уровень — радиус 5 м и всегда (Fast-зомби сгорает за 5 с) | редк. | 2 |
| `favorite_gun` | Любимое оружие | оружие в руках — любимое: другое не выпадает до конца забега; его магазин +10 %, перезарядка на 10 % быстрее | редк. | 1 |
| `precision` | Точность | разброс оружия в руках −15 % / −33 % (дробовик тоже) | обычн. | 2 |
| `supply_mg` | Поставка: пулемёт | пулемёт в руки + полный магазин + 3 магазина в запас (50 + 150) | редк. | 1 |
| `supply_shotgun` | Поставка: дробовик | дробовик в руки + полный магазин + 3 магазина в запас (6 + 18) | обычн. | 1 |

Веса: обычные 10, редкие 4. Иконки: белый атлас Modern GDR (`*_Bright`) и белые иконки Navidtbt (128 px),
тонируются цветом редкости; чего нет в паках — рисует `ArtSource/make_perk_icons.py` в `Assets/Sprites/Perks`
(`Flame.png` у пассивной агрессии; `FavoriteGun.png` — пистолет с цветочным узором и сердцем из дула, по
`Assets/REFs/Icons/lovely_weapon_logo.png`; `Armor1.png` / `Armor2.png` — плитник / полный бронежилет с воротником, наплечниками
и паховой защитой, по `plate_carrier*.png|jpg`; `Blast1.png` / `Blast2.png` — облако взрыва с шипами / взрыв мощнее
с кольцом лучей и обломками, по `explosion_logo.png`).

**Иконка по уровню:** `PerkConfig.IconPerLevel` (необязательно) — иконка уровня 1, 2, …; дальше последняя заданная,
иначе `Icon` (`PerkConfig.IconAt(level)`). Карточка показывает уровень, который даст выбор, панель паузы — текущий.
Сейчас: бронежилет (ур. 1 — плитник, ур. 2–3 — полный), мощные гранаты (ур. 1 / ур. 2 — взрыв мощнее).

**Текст на карточке** лежит в фиксированных рамках сверху вниз (название / описание / строка значения / «уровень N / M»),
каждая строка ужимается под свою рамку (UniText `AutoSize`: название 18–25, описание и значение 13–19), поэтому
длинное описание не наезжает на строку уровня. В панели паузы название и деталь — по одной строке с `AutoSize`
(деталь от 10 px), без переноса на следующую строку. Пламя горящих мобов — `BurnEffectBuilder` (вызывается из **Build Perks**):
`_Prefabs/Effects/BurnDamage.prefab` = распакованная копия ETFX `ToonFireTorchRed` без света, на высоте корпуса,
частицы в world space (тянутся за бегущим мобом), в `FxHolder` как `burnDamage`, `IsChild`, без длительности.
`SceneEffect.Hide` теперь чистит частицы (эффект из пула не вспыхивает на старом месте).

## Карточки в кампании (LootType.PerkCard)

В кампании перков между стадиями нет. Вместо этого каждая **волна** (стадия с квотой мобов или стадия со спавном по
таймеру; стадии «дойди до зоны» не считаются) один раз роняет лут-карточку (розовое кольцо, иконка
`Assets/Sprites/Bonuses/PerkCard.png`).

- **Откуда:** с моба, чьё убийство доходит до случайной доли квоты волны (`PerkConfigHolder.CardQuotaShare`,
  0.3–0.75). Для волн без квоты — после `CardKillsNoQuota` (8–18) убийств. Раньше карточка может выпасть из
  разбитого ящика или контейнера: шанс `CardBreakableChance` (35 %) на каждый разбитый объект.
- **Как устроено:** это отдельный запрос лута с источником `Quest`, поэтому карточка не исчезает со временем, а моб
  или ящик сохраняют свой обычный дроп. Логика — в `PerkCardSystem` (после `BreakableSystem`, перед `LootSystem`).
- Отряд ликвидаторов — тоже волна, хотя квоты у этапа нет: карточку роняет последний убитый боец отряда (`LiquidatorSystem.Die` → `SquadFallenComponent`; отряд = посты с одним `LiquidatorPost.Stage`).
- **Подбор:** `CollisionSystem` создаёт `RequestPerkOfferComponent`. В момент подбора звучит звук бонуса «Collect»
  (`PerkChoiceWindow.PlayPickupCue`, 2D, играет и в паузе; при появлении окна он не повторяется). `PerkSystem` через
  0.25 с открывает то же окно с тремя карточками (переброс за рекламу тоже работает). `PerkStateComponent` в кампании создаётся, только если
  карточки на уровне включены.
- **Где выключено:**
  - survival и Infinite Scroll (`PerkSystem.IsPerkRun`): там перки и так даются на каждой стадии;
  - уровни с `LevelConfig.AllowPerkCards = false`: туториалы. Флаг ставят `Build Perks` и билдеры туториалов.
    Чтобы выключить на другом уровне, снимите галку в конфиге.

## Перки в меню паузы

`PausePerksPanel` (runtime, в `PauseMenu`): стеклянная панель «УЛУЧШЕНИЯ · N» слева от карточки паузы. Строка на
каждый взятый перк в порядке выбора (`PerkStateComponent.Stacks`): круглый значок с иконкой цвета редкости, название,
«ур. 2 / 3 · +56 % к магазину» (`PerkConfig.DescribeCurrent`; у любимого оружия — название ствола). Больше 9 перков —
две узкие колонки (в строке только уровень). Нет перков — панели нет. Только отображение: геймпад остаётся на
кнопках паузы. Данные передаёт `PauseMenuSystem.TakenPerks` → `PauseMenu.SetPerks` при каждом открытии; на странице
камеры панель скрыта вместе с карточкой.

## Как добавить перк

Новый перк на существующий стат: строка в `PerkConfigBuilder.Catalogue()` и **Build Perks** (или правка ассета в
инспекторе). Новая «поставка» другого оружия: строка `Grant(Perk(..., PerkStat.WeaponGrant, ...), "<GunConfig asset>", магазинов)`.
Новый стат: член `PerkStat` (последний — `Spread`; новый последний = обновить `PerkExtensions.StatCount`), потребитель с `world.GetPerk(stat)` и строка в таблице выше.

## Не сделано / дальше

- Поведенческие перки (взрыв при убийстве, цепная реакция, рикошет, «последний шанс», вампиризм) — нужен новый код.
- Реальная рекламная сеть: реализовать `IRewardedAdsProvider` и подключить через `RewardedAds.SetProvider` при старте.
- Пометка рекордов survival, поставленных с перками, не нужна: перки есть у всех забегов survival.
