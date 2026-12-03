# Phase 5: open world (first slice)

The world is a set of **areas** joined by named **exits**. Chapters are story structure, not levels: nothing here
locks an area, and areas don't know about chapters. Later layers (boat/commute travel, door fades, quests, chapter
gating) build on this and are not done yet.

## Data

| Resource | File | What |
| --- | --- | --- |
| `WorldData` | `resources/world/world.tres` | `StartArea` (id) and the list of `Areas`. Set on the level root (`TestLevel` → `World`). |
| `AreaData` | `resources/world/areas/*.tres` | `Id` (stable, used by saves), `DisplayName` (shown on entry), `MapPath` (text map), `Exits`. |
| `AreaExitData` | sub-resources of an area | `Name` (unique in the area), `Marker` (map digit 1-9), `TargetArea`, `TargetExit`. |

The engine-free versions (`AreaDef`, `AreaExitDef`, `WorldDef`, with `WorldDef.Validate`) are in
`src/Core/World/`. Nothing is setting-specific: an area's look is its map letters plus the level's prop set.

Shipped areas: `village` ("The Village", `data/maps/test_map.txt`, the old test map) and `east_meadow`
("East Meadow", `data/maps/east_meadow.txt`, 22x18, a woodcutter's shed and two Bandits). The Village's east road
(`east_road`, marker `1`) leads to the meadow's `west_road` (marker `1`) and back.

## Exits in the map

Digits `1`-`9` in a text map are exit markers: walkable floor (painted like the floor next to them), all cells with
the same digit forming one exit. Put them in a gap of the border wall. An exit is also the entrance of the same
name: arriving through it puts the player on the cell just inside the middle marker cell (the walkable, non-exit
neighbour deepest in the map; `AreaTransitions.ArrivalCell`).

- **Triggering:** `LevelBuilder` checks the cell under the player's feet each physics frame. Stepping onto a marker
  fires the exit, but only after the player has stood off every marker since arriving (`ExitTrigger`), so you never
  bounce straight back. Dead players don't travel.
- **Edges:** an invisible wall runs round the outside of every map, so open exits can't be walked or knocked off
  into the void.
- **Connections must be two-way** (the target exit points back). `WorldDef.Validate`, the `ShippedWorld_IsValid`
  test and `tools/check_scenes.py` check names, markers, targets and the way back.

To add an area: write a map with a marker in its border, add an `AreaData` with an exit for each marker, add it to
`world.tres`, and add the matching exit on the neighbour.

## Transitions

`LevelBuilder.EnterArea` (deferred out of the physics step): remember the old area's ground items, free everything
the old area spawned (props, objects, enemies, pickups, the edge; all in group `area_content` or pickups), clear the
tiles, then build the new area: tiles, props, objects, edge, player at the entrance, enemies (minus defeated ones),
ground items, nav bake, camera limits and a camera snap. The player, HUD, inventory, equipment, health and the
debug tools are untouched. The area name shows in the HUD message line.

## Run state and saves

`WorldState` (Core) holds, per area id: `Visited`, defeated enemy spawns (`"x,y"` map cell of the `e`) and ground
items (item id, count, position). Defeated enemies stay dead (no respawn rule yet); an enemy you hurt but left alive
is back at full health next time. Loot and dropped items stay where they lie.

Save format **v2** (`SaveGameData`) adds `area` (current area id) and `world` (per-area state); `player.x/y` are in
that area. Loading a **v1** save migrates it (`SaveSerializer.Migrate`): it loads in the start area (the old single
map) with no world state, which is how v1 always loaded. A save whose area no longer exists loads at the start
area's player start. F9 still reloads the scene first (a clean slate, like R) and then rebuilds the saved area.

R after dying is a fresh run in the start area (run state isn't kept across a restart).

## Not done yet (later slices)

- Travel layers: boat/commute between regions, door/interior fades and a loading screen.
- Quests, chapters and gating; NPCs.
- Enemy respawn rules, opened chests and other persistent world objects.
- Several enemy types per area (every `e` is the level's Bandit for now).
