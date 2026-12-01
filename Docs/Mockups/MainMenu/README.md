# Main menu mockups — two UI styles

Static HTML mockups (1600×900) of the main menu and a few screens that show how each style carries over to the
whole UI. Open `index.html` in a browser (thumbnails of all screens) or any single file. Fonts load from Google
Fonts; offline the browser falls back to a system sans-serif.

Background scenes are 2D stand-ins for a **3D diorama behind the UI** (street / arena / parking lot rendered by
a scene camera), not images to ship. Bracketed values (`[—]`, `[м:сс]`, `v[0.0.0]`) are placeholders for real
data (`LevelProgress`, survival best run, build version).

| File | Screen |
|------|--------|
| `Main.html` | A · main menu: left glass column (logo, Continue/Campaign/Survival/Settings/Exit), horde card |
| `LevelSelectA.html` | A · level list (`LevelSelectButton` rows: completed / selected / not completed), details card with stats + Play |
| `UiKitA.html` | A · UI kit: colours, corner shape, fonts, button states, settings controls, HUD bars/ammo/objective, fail window |
| `MainB.html` | B · main menu over the Dinery parking lot, neon logo, pill buttons, best-run ticket |
| `PauseB.html` | B · pause card + HUD in the same style |

**Chosen: style B ("Diner neon")** — implemented in the game, see `Docs/NeonUiFeature.md`.

Editable originals live in the Claude design canvas "Crowds — макеты главного меню"; these files are an export.

## Style A — "Field tablet"

Graphite, acid-lime accent, asymmetric cut corners.

| Token | Hex | Use |
|-------|-----|-----|
| Background | `#0E1214` | screens, glass tint base |
| Surface | `#161C1F` | buttons, tiles |
| Stroke | `#2A3236` | outlines 2 px |
| Accent | `#C8F03C` | primary button, selection/focus outline |
| Danger | `#FF6B3D` | HP, death, threat |
| Ammo | `#F5B83D` | ammo counter, caliber chip |
| Shield | `#4FB3E0` | shield bar + timer |
| Text / muted | `#E8ECEA` / `#9AA5A8` | |

- **Shape (the signature):** `MPImage` · Rectangle · `CornerRadius (TL, TR, BR, BL) = (4, R, 4, R)`;
  R = 22 big button, 24 window, 18–20 regular button, 12 tile, 8 chip. Outline 2 px.
- **Focus / gamepad selection** = lime outline + dark-lime fill (`#1C2A14`), not a colour change alone.
- **Fonts (UniText):** Russo One for headings and big numbers, Rubik 400/500/700 for text and HUD.
- Windows (pause/win/fail) keep the existing `FrostGlass` under the panel.

## Style B — "Diner neon"

Night parking lot, cyan/pink neon, pills.

| Token | Hex | Use |
|-------|-----|-----|
| Background | `#120E1F` | |
| Surface | `#1D1730` / panel `#171228` | |
| Stroke | `#3A2F57` | outlines 2 px |
| Cyan | `#3FE0D0` | primary button, shield, headings glow |
| Pink | `#FF4F9A` | logo frame, HP, secondary accent |
| Ammo | `#FFD166` | |
| Text / muted | `#F2EEFA` / `#A9A0C2` | |

- **Shape:** `MPImage` · Rectangle, radius = half the height (pill), Outline 2 px.
- **Neon glow:** a second `MPImage` behind with the same radius, blur/falloff ≈ 16, alpha ≈ 0.4. No gradients —
  light only on accents.
- **Fonts (UniText):** Unbounded 500/800 for headings and numbers, Manrope 500/700/800 for text.

## 3D behind the menu — notes for implementation

- Put in the backdrop only what gameplay uses anyway: VAT crowd (`CrowdRenderSystem`), suburb kit / vehicles /
  arena pieces, `Crowds/Lit See-Through`, blood decals, Epic Toon FX. Shared assets stay loaded across
  `LoadSceneAsync`, and shaders/PSOs get compiled in the menu instead of on the first gameplay frame
  (record a `GraphicsStateCollection` and warm it up there).
- No menu-only heavy assets (unique hero models, skybox, big textures), no navmesh, no baked lighting.
- **Known memory issue:** `MainMenuController` → `LevelLibrary` → `LevelDefinition._levelPrefab` are hard
  references, so opening the menu loads every level prefab. Split the menu metadata from the prefab (Addressables
  `AssetReference` or a `Resources` path) and preload the hovered level asynchronously.
- The level-select backdrop follows the selected level (camera flies to that level's diorama) — pairs well with
  the hover preload.
