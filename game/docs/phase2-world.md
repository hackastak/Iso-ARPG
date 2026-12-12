# Phase 2: the world

## How the level is built

`scenes/levels/TestLevel.tscn` is the game level (the project's main scene is now the main menu, see game-shell.md; New game and Continue load this scene, and the headless and screenshot commands below name it). Its root script, `LevelBuilder`, reads
`data/maps/test_map.txt` (a plain-text map, parsed by the engine-free `Game.Core.MapData`) at startup and:

1. fills `Floor` (TileMapLayer, 4 deterministic floor variants) and `Walls` (TileMapLayer, wall blocks),
2. instances `scenes/props/Pillar.tscn` for each `o`, directly under the level so it Y-sorts with walls and the player,
3. moves the player to the `P` cell,
4. bakes the `NavRegion` NavigationPolygon (grid = traversable; wall/void cells and prop footprints = obstructions; agent radius 10 px),
5. sets camera limits from the map bounds plus a margin.

Since phase 5 the level is a set of areas: `LevelBuilder` loads the world's start area (`resources/world/world.tres`,
`StartArea = village`, whose map is still `test_map.txt`) through `AreaData.MapPath`, plus its seamless neighbours
(see `phase5-open-world.md`). The `MapPath` export above is the fallback when no world is set.

The layers are empty in the editor until the game runs. The map is data: edit the text file to change the level.

Map legend: `.` floor, `#` wall, `o` pillar on floor, `P` player start, `e` enemy spawn on floor (phase 3), space or `_` void.
(Superseded by the Gridwright legend: more floors, fences/hedges/low walls, letter props and buildings. See
`docs/art-gridwright.md`. `TestLevel` now uses `resources/tilesets/gridwright_2x.tres`; the placeholder TileSet below
still works with `LevelBuilder.Style = Placeholder`.)

## Tiles

- TileSet: `resources/tilesets/iso_placeholder.tres` (tile_shape isometric, layout diamond-down, 64x32, horizontal offset axis).
- `placeholder_floor.png`: 4 floor variants, 64x32 each. `placeholder_walls.png`: 2 wall blocks, 64x64 each (32 px tall cube).
  Regenerate with `python3 tools/gen_placeholder_tiles.py` (standard library only).
- Wall tiles have `texture_origin = (0, 16)` so the cube's footprint sits on the cell, and a diamond physics polygon
  `(0,-16) (32,0) (0,16) (-32,0)` on physics layer 0 (collision layer `world`).
- Godot puts the centre of cell (0,0) at (32,16) for these tiles. Both layers are therefore positioned at (-32,-16) in the
  scene so cell (x,y) is centred on `MapData.CellToWorld(x,y)` = `IsoMath.GridToScreen`.

## Y-sorting

`TestLevel` has `y_sort_enabled`. `Floor` is not sorted (it is a single layer at `z_index = -10`, always under everything).
`Walls` has `y_sort_enabled`, so each wall tile sorts by its cell centre against the player and the pillars (all direct
children of the level, origin at their feet). A character is drawn behind a wall when its feet are north of the wall cell's
centre on screen, and in front when they are south of it.

## Navigation and the path probe

Press `N` in the running game to toggle the overlay (nav mesh in cyan). While it is on, left-click to set point B: the
path from the player to B is drawn in yellow, with the straight line dashed in red for comparison.

While the overlay is on, left-click belongs to the probe and does not click-move or attack (Space still attacks). See phase3-combat.md and controls.md.

Launch args (after `--`): `--nav`, `--pathto=GX,GY`, `--probe` (self-test, prints PASS/FAIL, exits with a status code;
enemies are not spawned in this mode), `--no-enemies` (skip enemy spawns),
`--shot=PATH --at=GX,GY --zoom=Z --frames=N` (screenshot, needs a real window).

```sh
# self-test, no window
Godot --headless --fixed-fps 60 --path game res://scenes/levels/TestLevel.tscn --quit-after 20000 -- --probe
# screenshot with the nav overlay and a path
Godot --path game res://scenes/levels/TestLevel.tscn -- --shot=/tmp/path.png --at=3,15 --pathto=18,15 --zoom=1.2
```
