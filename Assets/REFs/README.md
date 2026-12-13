# References

Pictures the art is made after. Nothing here goes into a build. 3D references: `ArtSource/3dREFS`.

| Folder | What |
|---|---|
| `Weapons` | guns, grenade (`WeaponModelBuilder`, `ProjectileModelBuilder`) |
| `Equipment` | helmet, plate carriers |
| `Vehicles` | cars, trucks, wheels, wipers (`make_vehicle_details.py`, `VehicleBuilder`) |
| `Buildings` | facades, doors, windows, AC units, meters, utility boxes |
| `Props` | dumpsters, bins, drains, seats, lamps, bags, warning signs and tape, travel trailers, a portable toilet, barrel grills |
| `Textures` | surfaces: floor, asphalt, tiles, grass, snow, rust, plastic, sandbags, bark, tire prints |
| `Icons` | logos redrawn as UI icons |
| `Layouts` | level sketches |
| `Mobs` | `<Mob>_<view>.png` for the reference overlay on mob prefabs (skill `/mob-model`) |
| `Notes` | feedback screenshots |

The Python scripts in `ArtSource` find a picture by file name in any folder (`ref(name)`), so keep names unique.
`ice_skates_logo.png` is also copied by `HockeyLevelBuilder` (full path in code).
