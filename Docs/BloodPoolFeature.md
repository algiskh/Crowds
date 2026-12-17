# Blood pools

When too many blood decals pile up in one spot (a crowd dies there), they merge into **one big blood pool**. The pool grows while the stains fade out, turns **slippery** (like ice, but milder for the player), and stays until the end of the match. New blood never spawns deep inside a pool; the pool takes it instead. So the hottest spot of a fight costs **one** `DecalProjector` instead of dozens of overlapping ones.

## Flow

```
CollisionSystem / RequestPierceBloodTrail ──RequestDecalComponent(Id "Blood")──┐
                                                                               ▼
BloodPoolSystem (before DecalSystem)
  0. SuckStains    stains with BloodAbsorbComponent slide into the pool's centre (delay, swirl, shrink, fade);
                   done → lifetime 0, pool.Absorbed++
  1. UpdatePools   Grow follows the absorbed fraction (age fallback), projector size + fadeFactor, zone radius,
                   zone on at Grow ≥ SlipFrom
  2. FeedPools     blood request within NoDecalZone × R of a pool → request deleted, pool.Stains += FeedStain →
                   TargetRadius; the radius eases there at FeedSpreadSpeed m/s (slow spread, no twitch), up to MaxRadius
  3. RegisterFresh blood decals spawned last frame → BloodGrid; for each, TryStartPool
DecalSystem
  spawns the remaining requests; blood ones get BloodDecalComponent (Registered = false)
  fades every decal over its last FadeOutTime s (DecalProjector.fadeFactor), except stains being sucked in
  budget: more than MaxActive live decals (not fading, not being absorbed) → the oldest (least lifetime left) start
          their fade-out now; new decals live config.LifeTime × LifetimeScale
  on dispose: unregisters blood from the grid
```

**TryStartPool(seed).** It takes all registered blood decals within `ClusterRadius` of the fresh one. If there are at least `Threshold`:
1. Centre = their mean position.
2. Absorbed set = those decals plus every other blood decal within the pool radius.
3. Radius R = `StainRadius × √N × RadiusScale`, capped at `MaxRadius`. This is area parity: the pool covers the area of the N stains, so 12 stains give ×3.5 the radius, not ×12.
4. Rejected if:
   - `MaxPools` is reached;
   - another pool is closer than `Separation × its diameter` (default 1.5) or the two would overlap;
   - the centre, or a ring at 0.8 R, lies in any `ModifierZone` other than another pool (ice, oil slicks, water, sewer hatches, hedges).
5. The pool is created invisible. Absorbed decals leave the grid and get a `BloodAbsorbComponent`: each starts after a random delay (0..`AbsorbStagger` × `GrowTime`), then over `AbsorbDuration` × `GrowTime` slides towards the centre (accelerating, swirling by `AbsorbSwirl`°, to `AbsorbEnd` of its distance), shrinks to `AbsorbShrink` (`Decal.SetShrink`, projector width/height) and fades out. The pool's growth and opacity follow the summed progress of its stains, so it fills up as it sucks them in (default `GrowTime` 4 s). Offsets are relative to the pool, so the sector carry-over moves the flying stains too.

## Pieces

| | |
|---|---|
| `BloodPoolSettings` | Tuning, on `DecalsConfigHolder._bloodPool` (`Assets/_Data/DecalsConfigHolder.asset`): ids, threshold, radii, separation, max pools, growth, grips, colours, texture size, projection height, draw order |
| `DecalsConfigHolder.FadeOutTime` | Decals fade out instead of popping (all decal ids, default 0.5 s) |
| `DecalsConfigHolder` Budget | `MaxActive` 400 (PC) / `MobileMaxActive` 150, `MobileLifetimeScale` 0.35 (60 s → 21 s) below High graphics quality (`Docs/GraphicsQuality.md`; on Low stains are flat quads in one mesh). Each decal is a URP `DecalProjector`; without a cap a crowd on levels without pools piled 1 500 of them (Moto G31: 33 → 87 ms, `Docs/MobilePerf.md`). Bench keys `decalcap=N`, `decallife=k` |
| `LevelConfig.AllowBloodPools` | Per-level switch (Decals group). Off on `Level_Tutorial`, `Level_Key`, `Level_Hockey` and `Level_Mall`; their builders keep it off. On for Infinite Scroll, Cul-de-sac, Backyards, Baseball |
| `BloodGrid` (`BloodPool.cs`) | XZ hash grid of blood decal entities (cell = `ClusterRadius`), add/remove/query |
| `BloodPool` (`BloodPool.cs`) | Runtime pool: GameObject with a `DecalProjector` (own material clone of the blood atlas material, `Base_Map` = generated texture, `_DrawOrder` = −1, under the regular stains). It copies the stain prefab's projector box (depth, top at the stains' height, plus `ProjectionHeight` lift) and its **decal layer mask**, so it lands only on the floor, not on the player or mobs plus `BloodPoolZone`. The texture is a metaball field of the absorbed stains' offsets over a central body, edge/core colours, soft rim, built once at creation |
| `BloodPoolZone` | Round `ModifierZone`: `TractionModifier` `TractionBlood`, `PlayerGrip` 8 for the player and `MobGrip` 3 for mobs (uses the new `ModifierZone._mobModifiers`). Hockey ice is 3 |
| `BloodPoolStateComponent` | Singleton: grid, pool list, `BloodPools` parent object |
| `BloodDecalComponent` / `BloodAbsorbComponent` | Per-decal state, in `Components.cs` |

**Registration.** `BloodPoolSystem` sits right before `DecalSystem` in `EntryPoint.RegisterSystems()`. Its `IEcsDestroySystem` part frees the runtime materials and textures.

**Infinite scroll.** `CheckSectorSystem.MoveStaticObjects` carries the rear sector's decals forward, and `BloodPoolSystem.OnSectorMoved` moves that sector's pools the same way and rebuilds the grid. Pools ride with the floor, like the stains did.

## Blood blob

A grown pool counts the blood decal requests landing on it (`BloodPool.Fed`): anything within `BlobFeedZone` (1.1) ×
radius, not only the swallowed ones inside `NoDecalZone` (0.7) — with just the inner zone a pool hardly ever got there
(≤ 10/20 in a 550-kill Dinery run). At `BloodPoolSettings.BlobFeedCount` (20)
it gives birth: `BloodPoolSettings.Blob` (BloodBlob, **Tools ▸ Crowds ▸ Content ▸ Build Blood Blob**) rises from the centre,
the pool keeps `BlobKeep` of its stains and shrinks at `BlobShrinkSpeed`; at most `BlobsPerPool` per pool. Null `Blob`
= off. Per level: `LevelConfig._allowBloodBlobs`, `_bloodBlobsFrom` (first stage). See Docs/MoldBlobFeature.md.

## Cost

- **Per frame:** a few cheap checks per pool (8 max), plus one point-in-circle test per blood request, plus registering last frame's new blood decals (an O(1) grid insert and a 3×3-cell query each).
- **Pool creation:** one texture build, 128² × (stains + 1) `exp` calls, a few ms once per pool, plus one material clone.
- **Rendering:** the pool is one projector (a flat quad, `BloodPool.Flat`, on low graphics: `Docs/GraphicsQuality.md`). Inside 0.7 R no new stains are spawned, and the absorbed ones are gone within `GrowTime`.

## Tuning notes

- The defaults (12 stains within 2 m, stain radius 0.55 m) give a pool radius of about 1.9 m. Watch it on Infinite Scroll in a Fatman wave.
- If the pool looks like a flat disc, raise `TextureSize`, or reduce the central body in `BloodPool.BuildTexture` (`body = 0.55 R`).
- Player grip 8 is noticeably slippery but controllable. Lower it to make it ice-like.

## Пятна в стиле лужи

Атлас обычных пятен крови `Assets/Sprites/Blood.png` (материал `Assets/Shader/BloodAtlasMaterial.mat`) генерируется
`ArtSource/make_blood_decals.py` тем же алгоритмом, что текстура лужи (`BloodPool.BuildTexture`): метаболы, порог
альфы 0.5…0.62, цвет `EdgeColor` → `CoreColor` по глубине. 4×4 = 16 вариантов: ряд 0 — круглые брызги с отростками,
ряд 1 — направленные (капли летят в +V), ряд 2 — лужицы из нескольких долей, ряд 3 — россыпи капель.
`DecalsConfigHolder` Blood: `_atlasColumns/_atlasRows` = 4, `_size` 1.2 (пятна плотнее старых векторных брызг).
Поменяли цвета лужи — перезапустить скрипт с новыми `EDGE`/`CORE`.
