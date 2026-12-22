# SFX clustering (mass hits as one voice)

**Problem.** A grenade into a crowd killed 5–15 mobs in one frame. Each death effect (`SceneEffect`) played its own
`AudioSource` → 10 stacked copies of the same clip: loud, clipped, and with no sense of a mass hit. Mob shots and
melee strikes used `AudioSource.PlayClipAtPoint` (a new GameObject per sound).

**Solution.** Positional one-shots go through one service, `ECS.SfxPlayer`, and are played once per frame by
`SfxSystem` (registered right after `EffectsSystem`, the last producer).

## Flow

1. Producers queue: `SfxPlayer.Play(key, clip, position, template)`.
   - `EffectsSystem`: `SceneEffect.TryGetSound(out clip, out template)` → `effect.Show(playSound: false)` + queue.
     Effects dropped by the burst cap (`IsRedundant`) still queue their sound (taken from the prefab), so the count is
     the real number of hits, not just the ≤10 spawned visuals. Looping sources stay on the effect (not routed).
   - `RangedAttackerSystem` (mob shots) and `MeleeSpawnSystem` (strikes): key = sound id, `template = null`
     (= the old `PlayClipAtPoint` defaults: 3D, logarithmic 1..500 m).
   - `BonusSystem` follow effects and the player's weapon (`Weapon.AudioSource`) are untouched.
2. `Flush` groups same-key requests within `ClusterRadius` of the cluster's first request → one voice at their centre:
   - volume ×`1 + VolumeGainPerDoubling · log2(N)`, capped at `MaxVolumeScale` (10 hits ≈ ×2.2, not ×10);
   - pitch ×`lerp(1, MassPitch, t)`, 3D `spread` → `MassSpread`, where `t = log(N)/log(MassCount)`;
   - small random pitch jitter for variety.
   - **A lone sound (N = 1) is not clustered**: it plays exactly as before the feature — on the effect's own
     `AudioSource` (`SceneEffect.PlaySound(clip)`, the effect instance is passed as `owner`), via
     `AudioSource.PlayClipAtPoint` for mob shots/strikes, or (an effect dropped by the burst cap) on a pool voice
     with the template's exact settings, no headroom/jitter. Such voices are not joinable.
3. A cluster arriving within `RetriggerWindow` after a played voice of the same key nearby (deaths spread over 2–3
   frames) joins that voice: its count grows, volume/spread are re-applied without restarting the clip
   (`PlayOneShot` with full headroom, the count scale goes through `source.volume`).
4. Voices: a fixed pool of `MaxVoices` AudioSources under `<EffectParent>/SfxVoices`, settings copied from the
   template source (volume, pitch, mixer group, rolloff incl. custom curve, distances, priority…); oldest stolen.

`spatialBlend` is deliberately not changed with the count: the 2D part is not attenuated and would jump in loudness.

## Sources

- Death sounds are random variants in `SceneEffect._sounds`: `ZombieDeadEffect` 2 (`zombie_dead`, `zombie_dead_4`: the bright, short
  ones; Fast and all the others), `ZombieDeadEffectSlow` 2 (`zombie_dead_2/3`, lower and longer; effect `zombie_dead_slow`, every `Slow*` mob), so
  slow and fast zombies never share a scream, `ZombieDeadEffectFatman` 2, blobs 3 (`blob_dead_1…3`: pieces of their own squelch, pitched up and muffled). A sound
  longer than the effect's `Duration` (the new ones are 1.5–1.9 s, the effect 1 s) is played by a pooled voice, not by the effect's
  own source: pooling the effect would cut it.
- New recordings go through `ArtSource/make_combat_sounds.py` (trim, fades, one loudness) → `_Sounds/Boss`, `_Sounds/Deaths`, then
  **Tools ▸ Crowds ▸ Content ▸ Setup Combat Sounds** (`CombatSoundSetup`: import settings, variants, the car explosion).
- Poison ticks (`ToxicDamage`) sizzle: `_Sounds/Damage/toxic_damage_1…3`, synthesized by `make_combat_sounds.py toxic`, set by **Content ▸ Setup Toxic
  Damage Sounds**. Before, it was a zombie's death scream.
- A hit on the player (effect `playerHit`: bullets and contact) is a dull blow, `body_hit_1…4`, synthesized by `make_combat_sounds.py hits`. The old wet
  munching (`playerHit.mp3`) plays only while zombies eat the dead player or an ally: effect `corpse_eat` = the `blood` splash with that clip, every
  third splash of `CorpseEatingSystem`. Same script: `Guns/mg_shot` = `ar_shot` 16 % lower. Set by **Content ▸ Setup Body Hit Sounds**.
- During a bench run every queued sound is logged as `[Sfx] key: clip` (a device run can't be heard).

## Pause

`SfxSystem` calls `SfxPlayer.SetPaused(world.IsWorldFrozen())` every frame: the pooled voices (e.g. the 3.7 s blob
squelch) are `Pause()`d on the pause menu / perk cards and resumed after, voice start/end times shifted by the paused
time. Lone effect-owned sounds and `PlayClipAtPoint` are short and not held.

## Settings

`SoundHolder.Clustering` (`SfxClusterSettings`): `ClusterRadius` 5 m, `RetriggerWindow` 0.06 s,
`VolumeGainPerDoubling` 0.35, `MaxVolumeScale` 2.2, `MassCount` 8, `MassPitch` 0.92, `MassSpread` 120°,
`PitchJitter` 0.03, `MaxVoices` 16.

## Not done (ideas)

- Staggered 2–3 voices with 20–70 ms offsets and a dedicated "mass" clip at N ≥ 4 — need extra clip variants.
- Mixer group with a limiter for SFX.
