# Dialogue avatars

512² portraits in `Assets/Sprites/Portraits/` for `DialogueSpeaker.Portrait`. Ray's comes from a painted portrait (`Persons/Ray/tools/ava.py`);
the rest are renders of the game models until there are painted portraits (T-022).

1. `render_head.py` renders the head with three area lights on a transparent background, 1024², to `Temp/Avatars/r_<name>.png`:
   - Jody: `Persons/Jody/Jody_v2/Jody_BlackTee_High.glb` -1 (no apron, decision 2 in T-022)
   - Pete: `Assets/Model/SoldierUCP/ucp_soldier_helmet_vest_tpose.glb` +1
   - Doyle: `Assets/Model/SoldierUCP_NoHelmet/SoldierUCP_NoHelmet.fbx` -1
   - Cheerleader: `Assets/Model/Cheerleader/cheerleader_v2_10k (1).fbx` -1, texture `cheerleader_v2_10k_BaseColor.jpg` (not embedded)
   - all with `1024 64 .19 .092`
   - Doyle is then repainted by `doyle_age.py` (moustache, older: folds, crow's feet, weathered skin, stubble, grey temples,
     the hole in the fringe patched) → `r_doyle_old.png`, which `ava.py` uses. Coordinates are for the 1024² render above.
2. `ava.py [names]` puts them on a radial gradient tinted by the speaker's colour, rounds the corners like Ray's, writes
   `Portrait_<name>.png` and `Temp/Avatars/ava_sheet.png`.

After new pictures: **Tools ▸ Crowds ▸ Content ▸ Setup Dialogue Portraits**. `tape.py` draws the cassette (Tape); Liquidator = `ArtSource/Models/Liquidator/Liquidator.glb`,
Soldier = the helmet soldier.
