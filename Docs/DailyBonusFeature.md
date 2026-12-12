# Ежедневный бонус (Daily Bonus) — архитектура

Статус: **скелет** (2026-12-05). Есть типы данных, контракты и заглушки `TODO(T-004)`; ничего не подключено:
система не зарегистрирована в `EntryPoint`, ассетов нет, UI нет. План реализации — [`tasks/T-004.md`](tasks/T-004.md).

## Идея

Раз в сутки (новые сутки начинаются в 04:00 по местному времени) при входе в главное меню игроку выпадает
случайный бонус. Он нажимает «Забрать», и бонус действует во всех забегах до конца суток. Бонус
не меняет правил игры: это заметная добавка +10…25 %. Крупные значения даются только при условии
(низкое здоровье, толпа рядом) или против одного типа мобов/оружия.

## Поток

```
Главное меню ─► DailyBonus.GetStatus(holder)            ← роль и сохранение оффера дня (не перекидывается)
      │            CanClaim? ─► попап «Бонус дня» ─► DailyBonus.Claim() ─► Active = Offer, Streak, History, аналитика
      ▼
Загрузка уровня ─► DailyBonusSystem.Init
      │            DailyBonus.GetActiveFor(holder, levelId) → singleton DailyBonusComponent (нет бонуса → нет компонента)
      │            разовые статы старта: MaxHealth, StartReserveMagazines, StartGrenades, MagazineSize
      ▼
Каждый кадр ─► DailyBonusSystem.Run: DailyBonusComponent.Context (HP, время забега, с последнего килла/урона,
      │            магазин, толпа рядом) + регенерация
      ▼
Потребители ─► world.GetDailyBonus(stat, query) → множитель (1 = нет эффекта) или добавка (0)
```

## Файлы

| Файл | Что |
|---|---|
| `_Scripts/DailyBonus/DailyBonusEffect.cs` | `DailyBonusStat` (enum статов), `DailyBonusOperation` (Add/Multiply), полиморфные эффекты: `DailyBonusStatEffect` (стат + фильтры WeaponIds/Calibers/MobIds/DamageTypes/MeleeOnly), `DailyBonusOnHitModifierEffect` (модификатор на моба при попадании), `DailyBonusRegenerationEffect` |
| `_Scripts/DailyBonus/DailyBonusCondition.cs` | `DailyBonusContext` (снимок состояния) + условия: HealthBelow, TargetHealthBelow, RunTimeBelow, RecentKill, NoDamageFor, Magazine (первый выстрел / последние N %), Crowd |
| `_Scripts/DailyBonus/DailyBonusProgress.cs` | `DailyBonusState` (JSON в PlayerPrefs `daily.bonus.v1`), `IDailyBonusStore` + `PlayerPrefsDailyBonusStore`, `IDailyBonusClock` + `LocalDailyBonusClock`, `DailyBonusRoller`, фасад `DailyBonus` (GetStatus / Claim / GetActiveFor + debug) |
| `_Scripts/SO/DailyBonusConfig.cs` | один бонус: Id, категория, вес, иконка, ключи локализации, список эффектов (`[SerializeReference]`) |
| `_Scripts/SO/DailyBonusConfigHolder.cs` | каталог + правила: час смены суток, без повторов N дней, не та же категория два дня подряд, исключённые уровни (туториалы), радиус «толпы» |
| `_Scripts/ECS/DailyBonusSystem.cs` | `DailyBonusSystem` (Init/Run), `DailyBonusQuery`, `DailyBonusExtensions.GetDailyBonus` (сейчас возвращает нейтральное значение) |
| `ECS/Components.cs` | `DailyBonusComponent` (singleton: Config + Context + время последнего килла/урона) |

## Решения

1. **Эффект — это данные, а не код.** Почти все бонусы описываются одним `DailyBonusStatEffect`: стат, операция,
   значение, фильтры и условие. Новый бонус заводится ассетом, без кода. Код нужен только для нового *стата*:
   у каждого стата ровно один потребитель (таблица ниже).
2. **Не через `ModifierOwnerComponent`.** Модификаторы живут ограниченное время и есть только
   speed/shield/traction/DoT, а дневному бонусу нужны фильтры по оружию и мобу и статы старта забега. Поэтому
   у бонуса свой агрегатор, а потребители умножают на `GetDailyBonus` рядом с `GetModifier<T>`.
   Исключение — `DailyBonusOnHitModifierEffect`: он как раз выдаёт обычный `Modifier` мобу.
3. **Условия двух видов.** Состояние игрока (HP, время, килл, урон, магазин, толпа) считается раз в кадр
   в `DailyBonusSystem.Run`. Состояние цели (HP моба) подставляет потребитель в момент попадания через
   `DailyBonusQuery.TargetHealthFraction`.
4. **Детерминированный ролл.** Сид — `(InstallSalt, день)`, а оффер сохраняется сразу. Повторный вход в меню
   не перекидывает бонус. Перевод часов назад даст тот же бонус, вперёд — новый; для некоревой
   механики это допустимо. Для защиты достаточно подменить `IDailyBonusClock` на серверное время.
5. **Без накопления.** Пропущенные дни не копятся. Бонус действует только в день получения. `Streak` пока
   нужен только аналитике и будущей награде за серию.
6. **Туториалы исключены** (`DisabledLevelIds`), чтобы бонус не мешал обучению. Survival и кампания — с бонусом.
   Рекорды Survival с бонусом пока не помечаются (открытый вопрос в T-004).
7. **Сервисы через DI.** `DailyBonusConfigHolder` попадает в систему через `EcsCustomInject` (передаётся в `.Inject(...)`),
   а состояние забега лежит в мире (`DailyBonusComponent`), как требует CLAUDE.md.

## Стат → потребитель

| Стат | Операция | Где читать |
|---|---|---|
| MagazineSize | Add | экипировка оружия (`WeaponComponent` capacity: `PlayerSystem` / подбор оружия) |
| ReloadTime | Mul | `WeaponReloadSystem` |
| FireRate, Spread | Mul | `WeaponFireSystem` |
| BulletRange | Mul | `BulletSystem` |
| ShotSpeedPenalty | Mul | применение `GunConfig.ShotDebuffs/ReloadDebuffs` (сила замедления: `1 − (1 − v) · k`) |
| DamageDealt | Mul | `DamageSystem` (источник — игрок; фильтры по оружию, мобу, HP цели) |
| MeleeDamage | Mul | `MeleeSpawnSystem` (атакующий — игрок) |
| MeleeRecovery | Mul | `PlayerSystem` (кулдаун/восстановление удара) |
| GrenadeRadius | Mul | `ExplosionSystem` (гранаты игрока) |
| MaxHealth | Mul | инициализация игрока |
| DamageTaken | Mul | `DamageSystem` (цель — игрок; DamageTypes / MeleeOnly) |
| HealthPickup | Mul | `CollisionSystem` (подбор Health) |
| MoveSpeed | Mul | `PlayerMovementSystem` |
| Traction | Mul | `PlayerMovementSystem` (grip из `TractionModifier`) |
| ZoneSlowdown | Mul | `PlayerMovementSystem` (сила `SpeedModifier` от зон: вода, кусты) |
| PickupRadius | Mul | `CollisionSystem` (`MainHolder.LootRadius`) |
| StartReserveMagazines | Add | инициализация `AmmoInventoryComponent` |
| StartGrenades | Add | инициализация запаса гранат |
| PickupBonusDuration | Mul | `BonusSystem` (Lifetime клона модификатора) |

## Каталог: 36 бонусов

Ориентир по силе: безусловный бонус на всё — не больше 10–15 %; узкий (одно оружие, один тип мобов) или
условный — 20–25 %; разовый стартовый — примерно «один лишний подбор». Id — для ассетов и аналитики.

### Оружие
| # | Id | Название | Эффект | Как задаётся |
|---|---|---|---|---|
| 1 | `smg_mag` | Удлинённый магазин | +5 патронов в магазине SMG (30 → 35) | MagazineSize Add 5, WeaponIds=SMG |
| 2 | `pistol_mag` | Удлинитель пистолета | +3 патрона в магазине пистолета (10 → 13) | MagazineSize Add 3, Pistol |
| 3 | `mg_box` | Короб побольше | +10 патронов в ленте пулемёта (50 → 60) | MagazineSize Add 10, MachineGun |
| 4 | `shells_loader` | Быстрая зарядка | дробовик и обрез перезаряжаются на 20 % быстрее | ReloadTime ×0.8, Shotgun+SawedOff |
| 5 | `hollow_9mm` | Экспансивные 9 мм | +10 % урона оружию калибра 9 мм (пистолет, SMG) | DamageDealt ×1.1, Calibers=9mm |
| 6 | `tight_choke` | Кучная дробь | разброс дробовика и обреза −15 % | Spread ×0.85, Shotgun+SawedOff |

### Стрельба
| # | Id | Название | Эффект | Как задаётся |
|---|---|---|---|---|
| 7 | `tactical_reload` | Тактическая перезарядка | перезарядка любого оружия на 10 % быстрее | ReloadTime ×0.9 |
| 8 | `first_shot` | Первая пуля | первый выстрел из полного магазина: +50 % урона | DamageDealt ×1.5, Magazine(FirstShot) |
| 9 | `last_rounds` | Последний рывок | последние 25 % магазина стреляют на 15 % быстрее | FireRate ×1.15, Magazine(Below 0.25) |
| 10 | `run_and_gun` | Стрельба на ходу | замедление при стрельбе и перезарядке вдвое слабее | ShotSpeedPenalty ×0.5 |
| 11 | `suppression` | Подавление | попадание замедляет моба на 15 % на 1 с | OnHitModifier: SpeedModifier 0.85, 1 с |
| 12 | `zeroed_in` | Пристрелка | дальность пуль +15 % | BulletRange ×1.15 |

### Против врагов
| # | Id | Название | Эффект | Как задаётся |
|---|---|---|---|---|
| 13 | `disinfection` | Дезинфекция | +25 % урона по токсичным (Toxic, FastToxic, ToxicHelmet) | DamageDealt ×1.25, MobIds |
| 14 | `butcher` | Мясник | +20 % урона по толстякам (Fatman, FatmanStrong) | DamageDealt ×1.2, MobIds |
| 15 | `runner_hunter` | Охотник на бегунов | +25 % урона по быстрым (Fast, FastToxic) | DamageDealt ×1.25, MobIds |
| 16 | `counter_sniper` | Контрснайпер | +25 % урона по стрелкам и гренадерам (GunnerMob, GunnerBare, Grenadier) | DamageDealt ×1.25, MobIds |
| 17 | `crowd_control` | Разгон толпы | +15 % урона, когда в 5 м от игрока ≥ 5 мобов | DamageDealt ×1.15, Crowd(5) |
| 18 | `finisher` | Добивание | +20 % урона по мобам с HP ниже 30 % | DamageDealt ×1.2, TargetHealthBelow 0.3 |

### Защита
| # | Id | Название | Эффект | Как задаётся |
|---|---|---|---|---|
| 19 | `thick_skin` | Толстая кожа | +15 % максимального здоровья | MaxHealth ×1.15 |
| 20 | `gas_mask` | Противогаз | −30 % урона от яда (облака, люки, укусы токсиков) | DamageTaken ×0.7, DamageTypes=Poison |
| 21 | `second_wind` | Второе дыхание | при HP ниже 30 % входящий урон −15 % | DamageTaken ×0.85, HealthBelow 0.3 |
| 22 | `keep_distance` | Наручи | −10 % урона от ударов и укусов вблизи | DamageTaken ×0.9, MeleeOnly |
| 23 | `field_medic` | Полевой медик | аптечки лечат на 25 % больше | HealthPickup ×1.25 |
| 24 | `breather` | Передышка | после 5 с без урона +1 HP/с, но не выше 50 % HP | Regeneration 1/с, cap 0.5, NoDamageFor 5 |

### Мобильность
| # | Id | Название | Эффект | Как задаётся |
|---|---|---|---|---|
| 25 | `adrenaline` | Адреналин | +25 % скорости при HP ниже 30 % | MoveSpeed ×1.25, HealthBelow 0.3 |
| 26 | `light_step` | Лёгкий шаг | +5 % скорости всегда | MoveSpeed ×1.05 |
| 27 | `spiked_soles` | Шипованные подошвы | на льду, масле и крови скользит на 40 % меньше | Traction ×1.4 |
| 28 | `momentum` | Разгон | после убийства +10 % скорости на 2 с (обновляется) | MoveSpeed ×1.1, RecentKill 2 |
| 29 | `wader` | Болотные сапоги | замедление в воде и кустах вдвое слабее | ZoneSlowdown ×0.5 |
| 30 | `quick_start` | Быстрый старт | +15 % скорости в первые 30 с уровня | MoveSpeed ×1.15, RunTimeBelow 30 |

### Полезное (лут, бонусы, ближний бой, гранаты)
| # | Id | Название | Эффект | Как задаётся |
|---|---|---|---|---|
| 31 | `magnet` | Магнит | радиус подбора лута +40 % | PickupRadius ×1.4 |
| 32 | `stockpile` | Запасливый | +1 магазин стартового запаса каждого калибра | StartReserveMagazines Add 1 |
| 33 | `energy_drink` | Энергетик | подобранные бонусы (скорость, щит, ярость) действуют на 25 % дольше | PickupBonusDuration ×1.25 |
| 34 | `heavy_fist` | Тяжёлый кулак | +25 % урона в ближнем бою | MeleeDamage ×1.25 |
| 35 | `grenadier` | Гренадёр | +1 граната на старте уровня | StartGrenades Add 1 |
| 36 | `dense_filling` | Плотная начинка | радиус взрыва гранат +15 % | GrenadeRadius ×1.15 |

Запасные идеи (если какой-то бонус окажется скучным или ломающим): «Сборщик гильз» — +20 % патронов из коробок
(нужен стат AmmoPickup); «Удача» — +10 % шанс дропа с мобов (стат LootChance, `LootSystem`); «Долгий лут» — лут с мобов
исчезает на 50 % позже (`MainHolder.GetMobLootLifetime`); «Быстрый замах» — восстановление после удара −20 % (MeleeRecovery ×0.8).

## Бонус кампании «Закалка» (работает, 2026-12-12)

Отдельный бонус дня только для кампании. Он не зависит от ролла и каталога выше.

- **Когда:** первая смерть за день на любом уровне кампании, кроме интро. Действует со следующей попытки на всех уровнях
  кампании до смены суток (04:00). В Survival не действует.
- **Что:** урон по игроку ×0.9 (`PlayerConfig.CampaignBonus`: `Enabled`, `TouchOnly`, `DamageTaken`). `TouchOnly` включён:
  это поблажка за сенсорное управление, на ПК её нет.
- **Код:** `CampaignBonus` (день выдачи в PlayerPrefs `daily.campaignBonus.day.v1`, сутки считает `LocalDailyBonusClock`),
  `CampaignBonusSystem` (после `CheckEndSystem`: выдача, синглтон `CampaignBonusComponent`, строка в логе на старте уровня),
  множитель в `DamageSystem`, карточка в `FailWindow` на той смерти, что его дала. Аналитика: `campaign_bonus`.
