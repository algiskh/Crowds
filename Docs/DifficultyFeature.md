# Difficulty (player's choice)

Settings ▸ Геймплей ▸ **Сложность**: Лёгкая / Средняя / Высокая. Default until the player picks one: easy on touch
devices, normal on desktop. Not to be confused with `DifficultyLevel` (the stage of a level).

| | Лёгкая (`Easy`) | Средняя (`Normal`) | Высокая (`Hard`) |
|---|---|---|---|
| Circle where enemy grenades land (and the elite's death blast) | yes | no | no |
| Ring where a tick leaps to | yes | no | no |
| Player's grenade with auto-aim | flies to the locked enemy (3–10 m), any hold time | direction of the gun, distance by the hold time | as normal |
| Circle of the player's own grenade (while held and in flight) | yes | yes | yes |
| Hit of a liquidator sniper, share of the player's normal health | 50 % | 80 % | 80 % |

Normal and hard are the same so far: the next grades go into this table and `DifficultyRules`.

- `DifficultyRules` — the only place gameplay asks (`EnemyLandingMarkers`, `GrenadeAutoAim`, `SoftSniper`); add a property per rule, don't
  compare the enum elsewhere. Read live: a change acts at once.
- `GameSettings.Difficulty` — stored in PlayerPrefs `settings.gameplay.difficulty.v1`.
- `SettingsMenu.BuildDifficultyRow` — the row + hint, built at runtime on top of the gameplay tab.
- Consumers: `GrenadeWarningSystem`, `TickSystem.UseRing`, `GrenadeThrowSystem.TryGetAutoTarget`, `LiquidatorSystem.Fire`.
- Analytics: `difficulty` in `level_start` / `level_end`.
