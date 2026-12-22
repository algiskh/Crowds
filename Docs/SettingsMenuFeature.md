# Settings menu (tabs)

The main menu's **Настройки** button opens `SettingsPage`. A row of tabs sits over one shared
live-glass panel:

| Tab | Content |
| --- | --- |
| **Геймплей** | The **Автоприцел** toggle row with a hint and, on touch only, **Автоогонь** (`Docs/AutoAimFeature.md`) and **Вибрация** (`Docs/DamageFeedbackFeature.md`), runtime rows, also in the pause menu |
| **Графика** | **Качество** − / + (`Docs/GraphicsQuality.md`), camera options (Дистанция / Наклон − / +, Сбросить) + a live zombie preview, built at runtime by `SettingsMenu.BuildCameraTab` — `Docs/CameraSettingsFeature.md` |
| **Управление** | The existing rebinding list, `ControlsView` with `ControlsSettingsMenu` (`Docs/ControlsSettingsFeature.md`) |

## Scripts (`Assets/_Scripts/UI/Settings/`)

- **`SettingsMenu`** sits on `SettingsPage`. It holds `_tabs`, each entry being a `NeonButton` + a view
  `GameObject` + an optional `FirstSelectable`.
  - `Select(i)` shows that tab's view and hides the others. The active tab's pill becomes `Primary`, the
    others `Secondary`.
  - The default tab opens on every `OnEnable`.
  - Gamepad **LB/RB** cycle the tabs.
  - `DefaultSelectable` (the active tab's button) is what `MainMenuController.OpenSettings` focuses, via
    its `_settingsMenu` field.
  - The class binds the gameplay rows to `GameSettings` and refreshes them on `GameSettings.Changed`.
- **`SettingsToggleRow`** is an on/off option. The whole row is a `Button` (click, tap and gamepad Submit
  all toggle it), with the name on the left and `ВКЛ`/`ВЫКЛ` on the right in `_onColor`/`_offColor`. It is
  bound with a getter/setter pair: `Bind(get, set)`.
- **`GameSettings`** (+ `IGameSettingsStore`, `PlayerPrefsGameSettingsStore`) holds the non-binding
  options: `AutoAim`, `AutoFire`, `Vibration`, `Graphics`, the camera steps. `SetStore` swaps the backend (cloud and so on), the same way
  `ControlSettings` does for bindings.

## Layout

`NeonUiBuilder.RestyleSettingsPage` builds it. Run **Tools ▸ Crowds ▸ Neon UI ▸ 3. Build Main Menu**; it is
re-runnable.

- **Glass panel.** `SettingsPanel` is now a child of the page, not of `ControlsView`. It is sized around
  the controls header and list, and it stays visible on every tab.
- **Tab bar.** `Tabs` is a `HorizontalLayoutGroup` of three 240×67 pills placed just above the panel.
- **Views.** `GameplayView` and `GraphicsView` cover the panel rect with a padded `VerticalLayoutGroup`.
- **Reset.** The controls' Reset button moved from above the list to the bottom row, right of Back.
- **Wiring.** The builder adds and wires `SettingsMenu`, and assigns `MainMenuController._settingsMenu`.

## Adding an option

1. Add a property to `GameSettings`.
2. In the builder, add a `ToggleRow(view, "...Row", "Название")` and a field on `SettingsMenu`.
3. Bind the row in `SettingsMenu.Awake` and refresh it in `RefreshRows`.

For a Graphics option, put the row into `GraphicsView` and remove the placeholder label.
