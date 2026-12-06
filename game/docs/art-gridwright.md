# Gridwright art (tiles, props, characters)

The world and characters use the purchased packs **Gridwright Isometric Tiles**, **Interiors**, **Harbor** and
**Characters** (licence and links in `CREDITS.md`; the Harbor pack requires a credit, "Art by Gridwright"). Only the **2x** files are used: Gridwright draws on a 32x16 ground
diamond, so 2x is exactly our 64x32 tiles. Never scale the art in the engine; every sprite and tile uses nearest
(point) filtering (`texture_filter = Nearest` on `TestLevel`, the characters' `Visual` and the props).

## Files

- `art/gridwright/tiles/Sheets/<category>_2x.png` + `.json` (sprite rectangles), `isometric.json` (every sprite's
  footprint, anchor, height, shadow), the pack's `LICENSE.txt` and `README.txt`.
- `art/gridwright/characters/<name>/<name>_<anim>.png` + `<name>.json` for `knight` and `skeleton`,
  `effects/shadow.png`, `LICENSE.txt`, `README.txt`.
- `art/gridwright/interiors/Sheets/<category>_2x.png` + `.json` for `walls`, `bedroom`, `kitchen`, `living`, `shop`
  and `shadows` only (Gridwright Isometric Interiors), its `isometric.json`, `LICENSE.txt`, `README.txt`.
- `art/gridwright/harbor/Sheets/<category>_2x.png` + `.json` for `floors`, `docks`, `ships`, `buildings`, `market`,
  `lights`, `water`, `cargo` and `shadows` (Gridwright Isometric Harbor), its `isometric.json`, `LICENSE.txt`,
  `README.txt`.
- `tools/gen_gridwright_resources.py` copies these out of the zips in `~/Developer/GODOT/assets/` and (re)writes:
  - `resources/tilesets/gridwright_2x.tres` (the TileSet),
  - `resources/props/gridwright/*.tres` (one `PropData` per map letter) and `resources/props/gridwright_props.tres`
    (the `PropSetData` that `LevelBuilder.Props` uses),
  - `resources/props/interiors/*.tres` and `resources/props/interior_props.tres` (furniture for interior maps; an
    `AreaData.Props` override),
  - `resources/interiors/walls_<style>.tres` (`WallFinishData`: the full and cut-away wall pieces of one finish, for
    `AreaData.Walls`; `plaster`, `planks` and `stone` are generated, see `WALL_STYLES`),
  - `resources/props/harbor/*.tres` (harbor letters, listed in `gridwright_props.tres` with the outdoor ones) and
    `resources/harbor/dock_deck.tres` (`DeckFinishData`: the six dock deck pieces, see `DECK_PIECES`),
  - a `.png.import` next to each PNG (lossless, no mipmaps, same settings as the placeholder tiles).
  To add a character or a prop letter, edit `CHARACTERS` / `PROPS` / `OBJECTS` (interiors: `INTERIOR_PROPS` /
  `INTERIOR_OBJECTS` / `WALL_STYLES`; harbor: `HARBOR_PROPS` / `HARBOR_OBJECTS` / `DECK_PIECES`) at the top of the script and re-run it.

## Grid

Gridwright's `col` runs to the lower right and `row` to the lower left, the same as our grid x and y
(`IsoMath.GridToScreen`), so no conversion is needed. Characters' 8 rows are `s, sw, w, nw, n, ne, e, se` where
`s` faces down the screen and `se` is one step `col + 1` (screen down-right along the tile diagonal). Our facing index
(0 E, 1 SE, 2 S ... 7 NE, in "perceived" ground directions) maps onto those rows in `CharacterSheet.RowForFacing`.

## TileSet (`gridwright_2x.tres`)

Isometric, diamond-down, 64x32 (as before). Four atlas sources, laid out by `Game.Core.Tiles.GridwrightTiles`
(unit-tested against the sheets' JSON):

| Source | Sheet | Region | Tiles | Collision |
| --- | --- | --- | --- | --- |
| 0 | `floors_2x.png` | 64x32 | 11 materials x 3 variants | none |
| 1 | `blocks_2x.png` | 64x64, `texture_origin (0, 16)` | 11 materials x (3 blocks + half block) | full cell diamond, world layer |
| 2 | `fences_2x.png` | 64x64, `texture_origin (0, 16)` | wooden fence, low stone wall, hedge (16 joins each), 4 gates | full cell diamond, world layer |
| 3 | harbor `floors_2x.png` | 64x32 | water, deep water, cobble, sand, wharf boards x 3 variants (only water is used, for `~` and under decks) | none (`LevelBuilder.SpawnWater` adds the water's collision body) |

The block/fence tiles use the same origin and collision as the old placeholder walls, and sort at the cell centre
(`Walls` is a Y-sorted layer of the Y-sorted level). The level builder paints the tiles at runtime from the map, so
painting the layers in the editor has no lasting effect; change the text map instead.

## Map legend (`data/maps/*.txt`, `Game.Core.MapLegend`)

| Letter | Meaning |
| --- | --- |
| space, `_` | void |
| `.` `,` `:` `;` `=` `'` | floor: grass, dirt, cobblestone, flagstone, wooden planks, sand |
| `~` | water (`CellKind.Water`): harbor water tile; blocks walking, navigation and line of sight; no wall tile |
| `+` | dock deck: walkable floor over water; drawn with the `DeckFinishData` piece `Game.Core.World.DockDecks` picks (straight run or end), at `z_index -7`. Where a pier meets land, the land tile is redrawn at `z_index -6` over the posts. A marker on a pier also gets a deck (see `phase5-open-world.md`, Boat commute) |
| `#` | stone block (wall) |
| `w` `f` `h` | low stone wall, wooden fence, hedge (wall cells; they join to neighbouring walls) |
| `\|` | room wall (interiors): blocks like a wall, but has no tile and no floor; the area's `WallFinishData` draws full walls on the back edges of the room cells next to it and cut-away (low) walls on the front, so the room stays visible (`Game.Core.World.InteriorWalls`) |
| `P`, `e` | player start, enemy spawn |
| `1`-`9` | exit marker or travel stop: walkable floor; cells with the same digit are one exit to another area, or one stop of a travel route (see `phase5-open-world.md`). A door is a marker on the cell in front of a building's door, used with E. In a room's front wall (`\|` on both sides) it is a doorway and gets the low doorway piece. `0` is invalid |
| other lower case | prop on one cell, blocks the whole cell diamond: `o` rock, `t` oak, `p` pine, `i` birch, `d` dead tree, `u` bush, `r` stump, `x` campfire (animated), `z` brazier (animated), `b` barrel, `c` crate, `k` crates, `s` sacks, `v` woodpile, `l` lamp post, `g` signpost, `a` haystack, `n` tent, `m` anvil, `j` decorative (non-interactive) chest; openable chests are placed through area data, see `chests.md`; harbor: `q` rope coil, `y` anchor |
| other upper case | large object; fill its whole footprint with the letter: `C` cottage 2x2, `S` stone house 2x2, `L` log cabin 2x2, `D` woodcutter's shed 2x2, `E` mine entrance 2x2, `M` market stall 2 wide (along x), `N` market stall 2 deep (along y), `T` tower 1x1, `O` well 1x1; harbor: `W` warehouse 2x2, `F` fish stall 2 wide, `K` crane 1x1, `H` lighthouse 1x1 (animated), `B` rowboat 2 wide (floats: one still frame, a gentle vertical bob; oars don't row), `U` buoy 1x1 (animated, floats) |

Interior maps (areas whose `AreaData.Props` is `interior_props.tres`) read the letters as furniture instead. `_sw`
pieces have their back to the wall at row − 1 (put them along the back-right wall); `_se` pieces to the wall at
column − 1 (the back-left wall):

| Letter | Interior meaning |
| --- | --- |
| lower case | `b` barrel, `c` crate, `s` stool, `t` round table, `l` floor lamp, `m` nightstand (sw), `k` kitchen counter (sw), `n` stove (sw), `g` goods shelf (sw), `q` bookshelf (se), `r` wardrobe (se), `a` armchair (sw), `d` dining chair (se), `x` fireplace on the back-right wall, `y` fireplace on the back-left wall (both animated) |
| upper case | `B` single bed (se) 2 wide, `D` double bed (sw) 2x2, `T` dining table 2 wide, `K` shop counter (sw) 2 wide, `R` dresser (sw) 2 wide, `V` tavern table (se) 2 deep |

Under props, spawns, walls and objects the floor is taken from the neighbouring floor letters (most common one;
land beats water for everything but large objects, so shore props stand on land and floating `B`/`U` on water; keep
those one cell off the shore).
Large-object cells block walking, navigation and line of sight like walls (`CellKind.Object`). Two objects with the
same letter must not touch, or they merge into one rectangle (the builder warns if a rectangle doesn't match the
sprite's footprint). A letter without a `PropData` falls back to the grey `Pillar.tscn` (props) or an invisible
blocker (objects).

## Props and buildings (`PropInstance`)

Every prop blocks its **whole cell diamond** (`MapData.PropHalfWidth/Height` = 32 x 16), exactly like a wall cell, in
physics, navigation and line of sight. Smaller footprints (16 x 8) left slivers and wedges between neighbouring props and
fences (barrel + crate by the fence, woodpile + cabin) that were narrower than a character but still enterable, and the
player got wedged in them. Blockers now touch edge to edge, so every gap is at least a whole cell. Characters' feet are a
9 x 4.5 px ellipse as a convex polygon (not a scaled circle). As a safety net, a player or enemy that holds a direction for
1 s / 1.5 s without moving while overlapping something or in a dead-end sliver (`MapData.FindGapEscape`) is moved to the
nearest open spot. `GapTests` checks the shipped maps have no sealed pockets or dead-end slivers.

Each map prop/object becomes a `StaticBody2D` on the world layer, a direct child of the Y-sorted level, with its origin
at the middle of its footprint (the cell centre for one cell, the shared corner for 2x2). That point is also its Y-sort
point, so a character in front of the footprint draws over it and one behind is hidden. The sprite is placed with
Gridwright's anchor (`GridwrightPlacement.SpriteOffset`); the shadow sprite (same anchor) is drawn at 35% opacity with
`z_index -5`, i.e. on the ground above the floor layer and under everything standing. In interiors a shadow mask at
`z_index -4` hides any shadow that reaches past the room walls (see `phase5-open-world.md`, Doors and interiors).

Known limit: one sort point per sprite can't be right everywhere. A character standing level with an object's left or
right corner (same screen height as its sort point) can pop in front of / behind a roof overhang or a wide tree crown
as it moves up or down a few pixels. In front of and behind an object it is always right.

## Characters (`CharacterSprite`, `CharacterSpriteData`)

- `resources/characters/knight.tres` (player) and `skeleton.tres` (the Bandit, via `EnemyData.Sprite` in
  `resources/enemies/bandit.tres`). Switch an enemy's look by pointing its `EnemyData.Sprite` at another
  `CharacterSpriteData`.
- `Visual/Character` (a `CharacterSprite`) builds two `Sprite2D`s: the shadow (`effects/shadow.png`, centred on the
  feet, 35%, z -5) and the body. Each animation PNG is one texture with `Hframes = frames`, `Vframes = 8`; the body's
  offset is minus the JSON anchor (`64, 92` at 2x), so the feet point sits on the CharacterBody2D origin, where the
  collision circle, hurtbox, hitbox and Y-sort already are.
- `Game.Core.Animation.CharacterAnimator` picks the animation: death (holds the last frame) > attack > hurt > run /
  walk / idle. Walk vs run switches halfway between the sheet's walk and run speeds (34 and 77 px/s for the knight);
  both play faster or slower with the actual speed, clamped to 0.5x..2x (`CharacterSpriteData`). The player moves at
  220 px/s, faster than Gridwright's run cycle (77 px/s), so its feet slide a little at full speed.
- Attacks don't use the sheet's clock: `AttackFrames` maps the `AttackTimeline` onto the attack frames so the JSON's
  hit frame (frame 4 of 7) shows for the whole active window, the frames before it over the startup and the rest over
  the recovery. Combat timing is unchanged. The knight's block animation is not used yet.
- Hurt plays once on each hit (visual only for the player; the Bandit is also stunned by its brain). The Bandit's
  telegraph is the attack wind-up plus a warm tint (`Enemy.TelegraphTint`). On death the Bandit plays its death
  animation, then fades out.
