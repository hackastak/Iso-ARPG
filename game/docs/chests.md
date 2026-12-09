# Chests and persistent world objects

Openable chests as data (`ChestData`), placed in an area like NPCs, with their open state remembered on the
`WorldState` (save v5). Setting-agnostic: chests grant existing items through the loot tables and item resources already
in the game. Builds on pickups, the event bus and the interact priority (`dialogue.md`).

## Chest data

Resources in `game/resources/chests/` (`src/Data/ChestData.cs`, `ChestPlacementData.cs`):

- `Id`: stable and unique. Saves use `areaId/objectId` (`WorldState.ObjectKey`).
- `DisplayName`: shown in "[E] Open ...". Default "Chest".
- `Loot`: a `LootTableData` (the existing weighted table). Rolled once when the chest is opened.
- `Items`: fixed `ItemData` entries that always drop (list an item twice for a count of 2), in addition to a table roll.
- `RequiredItem`: reserved for a key later. **Unused**: opening does not check it. If set, the id must still be a real item
  (validated).
- **Look:** `ClosedSprite` / `OpenSprite` and their shadows. The shipped chests reuse the Gridwright `chest_closed` and
  `chest_open` frames already in `art/gridwright/tiles/Sheets/props_2x.png` (and the matching shadows). No new art.
- `OpenRange`: ground distance in px (default 56, the same as talking to an NPC).

A chest must have some loot (fixed items, a table, or both). Logic (`ChestLoot`, `ChestRules`, `ChestValidation`) is in
Core and covered by xUnit tests; `tools/check_scenes.py` checks the resources.

## Placement

An area lists chests in `AreaData.Chests` (`ChestPlacementData`: the `Chest`, `CellX`, `CellY`). The cell must be plain
floor in that area's map (not a wall, prop, marker, spawn, water or void) and must not be shared with another chest or an
NPC. `LevelBuilder` spawns them when the area loads (`ChestScene` = `scenes/chests/Chest.tscn`).

The map letter `j` is still a **decorative, non-interactive** chest in the outdoor prop set (`chest_closed.tres`). Openable
chests are not placed with `j` (a `j` and an openable chest on the same cell would stack). The Village camp's old `j` was
replaced by an openable chest on the same cell.

The chest is a static body on the world layer (blocks the player and enemies like a prop; it can't be hit), a direct child
of the y-sorted level, with its origin at the cell centre and the Gridwright sprite placed by its anchor.

## Opening

- **E** opens a closed chest in range ("[E] Open Chest"), after pickups and doors/docks (see below).
- The sprite switches to open, loot is granted once, and `ChestOpened(chestId, areaId)` is published on the bus.
- Loot goes into the bag first (and `ItemPickedUp` is published for what fit, so CollectItem quests count it). What doesn't
  fit is spawned as a pickup at the chest, using the same scatter as enemy drops. A message lists what was taken.
- An already-open chest has no prompt and cannot be opened again (no second roll).

## Interact priority

`InteractDirector` decides who gets E: an item in reach first, then the door or travel stop you are standing on, then the
**nearest** talkable NPC or closed chest. Documented and tested in `InteractPriority`.

## Persistent world state (save v5)

`WorldState` keeps a generic object map keyed by `areaId/objectId`. Today the only field is `Opened` (chests). The same
store can later hold other one-shot world objects (for example unique enemies) without a new save version if the new
fields stay optional.

`SaveGameData.objects` is that map (only objects that have been opened are written). On F9 the state is restored before
the world is rebuilt, so a chest already open stays open and empty after a load, after leaving and re-entering an area, and
after sailing away and back. **R** starts a fresh run (the scene reloads, so chests close again), like dialogue flags.
A v4 (or older) save migrates to v5 with no objects opened; quests, flags and everything else carry over.

## Shipped chests

All use real items (no story or unique keys):

| Id | Where | Loot |
| -- | ----- | ---- |
| `village_camp_chest` | Village, the camp nook in the north-east (the old decorative chest), cell (23,4) | `chest_supplies` table (bread, flint, firewood, dried meat; 2 rolls) |
| `east_meadow_chest` | East Meadow, on the grass just west of the campfire and signpost, cell (13,14) | 1 firewood, plus `chest_supplies` |
| `harbor_chest` | Harbor, on the cobbles along the north quay (east of the warehouse, not on the pier or the Test Dockhand), cell (13,4) | 1 flint, plus `chest_supplies` |
| `cottage_chest` | Inside the cottage, on the planks at the back of the room, cell (4,2) | Always 2 bread and 1 dried meat (no roll) |

`resources/loot/chest_supplies.tres` is the shared outdoor table.

## Adding a chest

1. Create a `ChestData` in `resources/chests/` (id, loot and/or fixed items, closed/open sprites; you can copy an existing one).
2. In the area's `AreaData`, add a `ChestPlacementData` to `Chests` with a plain floor cell.
3. Run `python3 tools/check_scenes.py` and the tests.

## Limitations

- `RequiredItem` is unused (chests are never locked).
- Enemies path through a chest's cell and push against its body (same as NPCs and props).
- Opening is instant (no lid animation beyond the sprite swap). It plays the `chest_open` sound cue (see audio.md).
- Loot is not pre-rolled into the save: a v5 save remembers only that the chest is open, not the items it gave (those are
  already in the bag or on the ground).
- Unique-enemy persistence is not in this slice.
