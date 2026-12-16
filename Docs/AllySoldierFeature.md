# Allied soldiers

NPC soldiers (`Assets/Model/SoldierUCP`) that follow the player in formation and shoot with an infinite-reserve AR.
Test level: winter (`Level_11_Winter`), two of them wait at the hood of the wreck.

## Build

**Tools ▸ Crowds ▸ Content ▸ Build Ally Soldier** (`Editor/Npc/AllySoldierBuilder`, re-runnable; then re-run **Build Winter Level**):
Humanoid import of the model and clips, material, `_Animations/Npc/AllySoldier.controller`, `_Prefabs/Npc/AllySoldier.prefab`,
and `_Data/Weapons/AllyAR.asset` — a copy of `ARConfig` (30 rounds, damage 30) made **once**; tune the asset freely.

Skins without the helmet (same stats, clips and controller), SoldierUCP body and rig + another head, one 2048 atlas,
made by `ArtSource/Models/SoldierNoHelmet/build.py` (Blender): `AllySoldier_Survivor.prefab` (`-- survivor`, the head of
the player's Survivor) and `AllySoldier_NoHelmet.prefab` (`-- ucp`, the SurvivorUCP head).

## Placing on a level

`AllySoldier` prefabs under an object with `AllySquad`. They wait until the squad joins:
- `Join On Approach` (default): the player comes within `Join Radius` of any of them;
- from code: `AllySystem.Join(world, squad)` — **the hook for the future cutscene**: untick Join On Approach, call it
  after the dialogue.

Without an `AllySquad` parent a soldier follows from the start. Stage gate: `AlliesJoinedCondition`.

## Behaviour (`ECS/AllySystem`, after `CollisionSystem`, before `DamageSystem`)

- Formation: `FormationTable` wedge behind the player, oriented by the player's last *movement* (not aim), NavMeshAgent,
  start/stop hysteresis. Regrouping is unhurried: the formation turns at 90°/s and a soldier runs no faster than the
  player unless more than 2.5 m behind its slot (then up to `Max Speed`).
- `AllyIndicator` over the head (cyan arrow + health bar): from joining until its death or the player's.
- Calm (no mob within `Alert Range` of the soldier or the player for `Calm Delay`): standing = full-body idle, moving =
  lowered gun. The pack has no lowered-gun run, so it is `rifle run` legs + the idle's arms on the masked UpperBody layer.
- Combat: gun up, faces the target and strafes (`PlayerAnimator` blend trees). Target = nearest visible mob within
  `Fire Range`; one another soldier shoots at counts as farther. Reload when the magazine is empty; `Reload Voice` (per soldier, empty = silent) is called out at its start.
- Damage: mob contact (the mob's own damage/cooldown), melee strikes, enemy bullets, plus `Hit Invulnerability` seconds
  after each hit. Mobs chase the nearest of the player and living soldiers (`ZombieTargetComponent.Always`).
- Player death: they are `FriendlyNpcComponent`, so the fail window opens over a living world — the horde goes for the
  soldiers, they fight on (spawns included) until the last one dies, then the usual full stop.
- Death: one of two clips at random; the body stays, the agent is off, it is no longer a target.

## Not covered

Ticks don't leap on soldiers; explosions and modifier zones don't affect them; they can't be healed and are not saved by
checkpoints (a respawn reloads the level with them waiting again).
