# Phase 5: open world

The world is a set of **areas** joined by named **exits**. Chapters are story structure, not levels: nothing here
locks an area, and areas don't know about chapters. All three decided travel layers are in: layer 1 (seamless outdoor
joins between neighbouring areas), layer 2 (a boat commute between regions, behind a fade with a travel card) and
layer 3 (building doors into interiors, with a short fade). The quest backbone, chapters as data and dialogue are in too
(`quests-and-events.md`, `dialogue.md`); chapter gating is not designed or built yet. Links that aren't seamless are
swaps behind a short fade.

## Data

| Resource | File | What |
| --- | --- | --- |
| `WorldData` | `resources/world/world.tres` | `StartArea` (id), the list of `Areas` and the list of travel `Routes`. Set on the level root (`TestLevel` → `World`). |
| `AreaData` | `resources/world/areas/*.tres` | `Id` (stable, used by saves), `DisplayName` (shown on entry), `MapPath` (text map), `Exits`; for interiors also `Props` (furniture set instead of the level's) and `Walls` (`WallFinishData` for room walls `\|`). |
| `AreaExitData` | sub-resources of an area | `Name` (unique in the area), `Marker` (map digit 1-9), `TargetArea`, `TargetExit`, `Seamless` (outdoor join vs swap; both ends must agree), `Use` (`Walk`: stepping on the marker leaves; `Interact`: E on the marker leaves, for building doors). |
| `TravelRouteData` | `resources/world/routes/*.tres` | A two-way commute: `Id`, `FromArea`/`FromMarker` and `ToArea`/`ToMarker` (the two stops; a stop is a map digit that is not an exit), `Vehicle` (`Boat`, `Cart`; only changes the words for now), `TravelTime` (seconds of travel card, 1-10, default 2.5), `Cost` (reserved, unused: travel is free). |

The engine-free versions (`AreaDef`, `AreaExitDef`, `WorldDef` with `WorldDef.Validate`, `WorldLayout`, and
`TravelRouteDef`/`TravelRoutes`) are in
`src/Core/World/`. Nothing is setting-specific: an area's look is its map letters plus the level's prop set.

Shipped areas: `village` ("The Village", `data/maps/test_map.txt`, the old test map) and `east_meadow`
("East Meadow", `data/maps/east_meadow.txt`, 22x18, a woodcutter's shed and two Bandits). The Village's east road
(`east_road`, marker `1`) is joined seamlessly to the meadow's `west_road` (marker `1`). The meadow's west column is
the Village's east wall (stone `w`, with the road through it), so the two maps overlap by that column.

Region: `harbor` ("The Harbor", `data/maps/harbor.txt`, 24x18, Gridwright Isometric Harbor art): a quay with a
pier (stop marker `1`) out into the water, a warehouse, a fish stall, a crane, a lighthouse, a moored rowboat
alongside the pier (east of marker `1`, the same layout as the Village dock) and buoys, and three Bandits on the
grass behind. It has no exits; the only way in or out is the boat (route `village_harbor` to the Village dock,
marker `5`, on the south shore).

Interiors: `cottage` ("Cottage", plaster walls), `stone_house` ("Stone House", stone walls) and `log_cabin`
("Log Cabin", plank walls), small rooms in `data/maps/interiors/`, each with one exit `door` (marker `1`, a doorway
in the front wall) linked to the Village's `cottage_door` (`2`), `stone_house_door` (`3`) and `log_cabin_door` (`4`).

## Exits in the map

Digits `1`-`9` in a text map are exit markers: walkable floor (painted like the floor next to them), all cells with
the same digit forming one exit. Put them in a gap of the border wall. Both ends of a link must point at each other
and agree on `Seamless`; `WorldDef.Validate`, the `ShippedWorld_IsValid` test and `tools/check_scenes.py` check names,
markers, targets, the way back and the seamless flag.

To add an area: write a map with a marker in its border, add an `AreaData` with an exit for each marker, add it to
`world.tres`, and add the matching exit on the neighbour.

## Seamless joins (travel layer 1)

**Layout.** `WorldLayout` places every area on one iso grid. A seamless link puts the two exits' marker cells on the
*same* world cells, so the maps overlap there (usually one shared border row or column) and the road runs straight
through. Areas joined that way form a component with fixed offsets (normalised so its top-left is cell (0,0)): the
Village is at (0,0) and the meadow at (29,7). Rules, all checked by `WorldLayout.Build` and the tests:

- the two markers must have the same shape (they must line up cell for cell);
- where two areas overlap, their cells must be the same letter and be plain floor or wall (no props, spawns or
  buildings there, so nothing is drawn, collided or spawned twice);
- loops of seamless links must close.

**Combined map.** The loaded areas are composed into one `MapData` the size of the whole component (unloaded areas
are void), so world positions never move as neighbours come and go. Seamless markers become the floor around them;
swap markers stay. That one map drives tiles (repainted cell by cell, only where the tile changes, so nothing
flickers), wall joins across the border, navigation (one bake over the loaded areas, so enemies path across),
line of sight and aggro (enemies' and the player's `Map`), and the gap safety net. Props, buildings, enemies and
ground items are still direct children of the one y-sorted level, so they sort across the border.

**What's loaded.** The current area plus its seamless neighbours (`WorldLayout.LoadSet`). The current area is the one
under the player's feet; on the shared cells of a join the one you came from wins, so it only changes once you are
fully across (no flapping on the border). When it changes, the HUD shows the area name and, if the loaded set
changes, areas no longer next to you are unloaded (their ground items saved to the world state first) and new
neighbours are built. No player move and no camera snap; camera limits cover the loaded areas. With only the Village
and the meadow, both are always loaded.

**Edges.** Invisible walls run only along floor cells that face void (`MapData.VoidEdges`): the true edges of the
loaded world, e.g. a swap exit in a map's border, or a join whose neighbour isn't loaded. Joined cells aren't void, so
the join has none. Both shipped maps are walled all round, so today there are no edge walls at all.

**Ownership.** Enemies belong to the area they spawn in (their spawn key is the area-local cell, as before) and are
freed with it; one that chased you over the border goes when its own area unloads and is back at its spawn next
time, unless it was killed. A ground item belongs to the area its position is in (shared cells: the first area in
world order), whoever dropped it.

## Doors and interiors (travel layer 3)

A building's door is an ordinary swap exit with `Use = Interact`, its marker on the floor cell in front of the
sprite's door. Walking over it does nothing; standing on it shows "[E] Enter <name>" and E goes in. E still picks
items up first: if an item is in reach, E takes it (whichever of the inventory and the level sees the key first), and
the next E uses the door. Walking into the door cell was the other option; it was not used because the door cells are
on paths the player walks past, and walking past a house should not pull you inside.

The building itself (`C`, `S`, `L` footprints) is solid, so the door is the only way in. Arriving through a door
(`AreaTransitions.ArrivalCell` with `Interact`) puts the player on the door cell itself, in front of the building and
outside its footprint; nothing fires until E, so there is no bounce. `WorldDef.Validate` checks that a door's marker
is walkable and next to a large object, and that it isn't seamless.

An interior is an area like any other (not seamless, so it is its own load set). Its map rings the room with room
walls (`|`): no tile, no floor, blocking walking, navigation and sight, with a collision body built by `LevelBuilder`.
`InteriorWalls.Pieces` puts the finish's full walls on the back edges of the room and cut-away walls on the front
(Y-sorted at the front cell's centre, so characters in the room draw behind them), and a doorway piece on the exit
marker in the front wall. The exit is `Use = Walk`: walk out through the doorway. You arrive one cell inside it, so
you don't bounce straight back out.

`AreaTransitions.Resolve(world, maps, area, marker, use)` is the whole transition path in Core (which exit, which
area, which arrival cell; null when that use of the marker does nothing). The level uses it for both kinds of swap.

Interior floors are ordinary floor glyphs in the map: `=` planks in the cottage and log cabin, `;` flagstone in the
stone house (not `.`, which is grass). A furniture cell with no floor next to it (a bed boxed in by walls) takes the
nearest floor reached through neighbouring furniture (`MapData.FloorGlyphAt`), so nothing falls back to grass.

Shadows are flat sprites at `z_index -5` with nothing clipping them, so in a room they would spill past the walls onto
the void outside. For any area with room walls, `LevelBuilder` adds a shadow mask: the clear colour drawn at
`z_index -4` (`LevelBuilder.ShadowMaskZ`) over every `|` and void cell around the room, 5 cells past the map. That is
above the shadows and below walls, furniture and characters, so shadows stay on the room floor (under furniture and in
the doorway too). Outdoor areas have no `|` walls and get no mask. Not masked: the small ground-item shadow
(`Polygon2D` at z 0), which can only sit inside the room.

The woodcutter's shed (`D`) is an open shed with no door, so it has no interior; the stall, well and tent are not
enterable either.

## Boat commute (travel layer 2)

**Stops.** A travel stop is a map digit that no exit uses, named by a `TravelRouteData` in `WorldData.Routes`. Like
a door it is `Interact`: standing on it shows "[E] Sail to <destination>" and E starts the trip (E still picks items up
first). You arrive on the other stop's marker (`AreaTransitions.ArrivalCell` with `Interact`, the middle cell), so
nothing fires until E and there is no bounce. Routes are two-way; a stop belongs to one route.

**Trip.** `LevelBuilder.BeginTrip`: input is locked, the screen fades to black (0.4 s) with the card "Sailing to
<destination>…" over it, the destination area is built behind the black at the start of the card (so the load hitch
is hidden), the card holds, then fades back and the HUD shows the area name. `TravelRoutes.Timing` splits the
route's `TravelTime` (2.5 s) into fade in, hold and fade out (fades shrink to a third each for short trips). There
is no playable ride. Saving is refused during the trip ("Can't save while travelling", `LevelBuilder.IsTravelling`);
after it the save is an ordinary v2 save of the destination area, so F5/F9 work as for any area change. R after dying
cancels a trip (card hidden).

**Water and docks.** Three glyphs came with it (legend in `art-gridwright.md`):

- `~` water (`CellKind.Water`): a water floor tile (TileSet source 3, harbor floors), not walkable, no navigation,
  and it blocks line of sight like a wall (enemies don't aggro across a bay; sight uses `MapData.IsBlocked`, change it there if that
  feels wrong). `LevelBuilder.SpawnWater` adds a collision body over it.
- `+` dock deck: walkable floor over water (its ground is water, `MapLegend.GroundOf`). `DockDecks` picks the deck
  piece from the run (straight along the longer axis, an end piece where the deck stops at water), drawn from
  `resources/harbor/dock_deck.tres` (`DeckFinishData`) at `z_index -7` (`LevelBuilder.DeckZ`), above the floor and
  below shadows. Where a pier meets land, the land floor tile is drawn again at `z_index -6` (`LevelBuilder.LandCoverZ`)
  on each land cell next to a deck, so the posts are hidden by the ground and the planks butt up against it. A stop
  marker on a pier counts as deck, so the pier runs to its tip.
- `'` sand: ordinary floor.

`MapData.FloorGlyphAt` prefers land: a non-object cell (a prop on the shore) takes the most common land floor next
to it, then water; an object cell (a building or a boat) takes the most common ground of any kind, so floating
objects (`B` rowboat, `U` buoy) sit on water and shore buildings on land. Keep floating objects one cell off the
shore and buildings off the waterline. `TravelRoutes.Validate` checks a `Boat` stop is on or next to water.

**Checks.** `TravelRoutes.Validate` (called from `WorldDef.Validate` with the routes): ids set and unique, stops in
different areas, travel time 1-10 s, cost not negative, the stop areas exist, each marker is 1-9, in its map,
walkable, not also an exit there, not shared with another route, and at water for a boat. A map digit with no exit
and no route is still an error. `tools/check_scenes.py` checks the same on the `.tres` files; the
`ShippedWorld_IsValid` test requires every area to have an exit or a route.

To add a route: put a digit on each end (on a pier for a boat), add a `TravelRouteData` under
`resources/world/routes/` and list it in `world.tres` → `Routes`. A new region is an `AreaData` with no exits (or its
own) in `Areas`.

## Swap exits

A link with `Seamless` off keeps the hard swap: its marker stays in the combined map, and stepping onto it (after
having stood off every marker since arriving, `ExitTrigger`) unloads everything and builds the target area plus its
own seamless neighbours, with the player just inside the target exit (`AreaTransitions.ArrivalCell`) and the camera
snapped. Areas on either side of a swap are in different components. Every swap (doors included) is behind a short
fade to black and back (`LevelBuilder.FadeTime`, 0.18 s); input is locked during it. Seamless crossings never fade.
Small areas get camera limits of at least one screen around their middle, so a room sits in the middle of the view.

## Run state and saves

`WorldState` (Core) holds, per area id: `Visited`, defeated enemy spawns (`"x,y"` map cell of the `e`) and ground
items (item id, count, position, and since v7 the item's rarity and affix roll). Defeated enemies stay dead (no respawn rule yet); an enemy you hurt but left alive
is back at full health next time. Loot and dropped items stay where they lie.

Save format **v2** (`SaveGameData`) adds `area` (current area id) and `world` (per-area state); `player.x/y` are
pixels in that area's own coordinates (not world coordinates), so saves don't depend on where an area sits in the
layout, and saves made before seamless joins still load in the right place. The saved area is the current area
(feet rule above), so saving on the border is fine: loading builds that area and its neighbours and puts you back on
the same spot. Before saving, the ground items of every loaded area are written to the world state.

Loading a **v1** save migrates it (`SaveSerializer.Migrate`): it loads in the start area (the old single map) with no
world state, which is how v1 always loaded. A save whose area no longer exists loads at the start
area's player start. F9 still reloads the scene first (a clean slate, like R) and then rebuilds the saved area
and its neighbours.

R after dying is a fresh run in the start area (run state isn't kept across a restart).

Save versions since then (the current save is **v9**, `SaveSerializer.CurrentVersion`):

| Version | Adds | Older saves migrate with |
| ------- | ---- | ------------------------ |
| v2 | current area (`area`) and per-area world state (`world`) | v1 loads in the start area with no world state |
| v3 | quest state (`quests`, `quests-and-events.md`) | no quests started |
| v4 | dialogue flags (`flags`, `dialogue.md`) | no flags set |
| v5 | opened world objects (`objects`, `chests.md`) | no objects opened |
| v6 | tracked quest (`trackedQuest`, `objective-tracking.md`) | the first active quest is tracked on load |
| v7 | item rarity and affix rolls (`roll`, `equipmentRolls`, `loot.md`) | every item Common |
| v8 | the hunger meter (`player.hungerFraction`, `hunger.md`) | hunger starts full |
| v9 | placed camps (`camps`: area id + area-local x, y; `camp.md`) | no camps set up |

`SaveSerializer.Migrate` applies these steps in order.

## Not done yet (later slices)

- Travel layer 2 polish: a playable or animated boat ride, travel costs (`Cost` is there and unused), a route map
  or choice of destinations at a stop, shore foam and quay walls (the harbor pack has them), and a carts/caravan
  vehicle with its own art (`Cart` only changes the words).
- Animated doors (the interiors pack has door sprites), the woodcutter's shed, tower and mine interiors, dungeons and
  caves (same door mechanism: an `Interact` exit next to the entrance object and an interior map).
- Chapter gating and real NPC content (the event bus, quests and chapters are in `quests-and-events.md`; NPCs and dialogue in `dialogue.md`).
- Enemy respawn rules and other persistent world objects (opened chests are in: `chests.md`).
- Several enemy types per area (every `e` is the level's Bandit for now).
- Loading neighbours in the background: a load happens in one frame (fine at this size; a big area may hitch).
- A third outdoor area: unloading behind the player is covered by the Core tests (a three-area chain) but with only
  two areas it never happens in game yet.
