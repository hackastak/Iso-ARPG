# Objective tracking: marker, compass and HUD line

One quest at a time is **tracked**. Its current objective gets a bobbing marker over the target, an edge-of-screen
compass arrow when the marker is off screen, and a one-line tracker under the top-right corner. Setting-agnostic and
data-driven: nothing here knows about boats, bandits or any story. Pure logic lives in Core (xUnit tests in
`ObjectiveTrackingTests.cs`); the nodes are thin.

## Controls

| Key | What |
| --- | ---- |
| J, then **Track** | Track that quest (the tracked one shows "Tracking" and a ◆) |
| **T** | Cycle the tracked quest through the active ones (a toast names it) |

## Which quest is tracked (`QuestTracking`, Core)

- A quest that starts becomes the tracked one: the most recently started active quest. This includes a quest that starts
  while you track another by hand (the toast says "New quest").
- You can pick any **active** quest (Track button) or cycle with T. Completed or unstarted quests can't be tracked.
- When the tracked quest completes, tracking falls back to the most recently tracked or started quest that is still
  active, and to nothing when none is.
- The tracked quest id is saved (save **v6**, `trackedQuest`; v7 later added item rolls, see loot.md; the save is v8 now, see hunger.md). A v5 or older save loads fine and tracks the first active
  quest; a saved id that is no longer active is ignored the same way. The order of the other active quests is not saved
  (after a load they follow the quest book's order).

## Which objective (`ObjectiveFocus`)

Objectives count in parallel, so the tracker shows the **first unfinished objective that has a target**; if none has a
target it shows the first unfinished one (the line only, no marker). The line reads `Quest title: Defeat the bandits in
the Harbor 1/3` (the objective's own text plus the counter).

## Where it points (`ObjectiveTargets`, Core)

An objective resolves to a **target**: an area id plus an optional area-local map cell. Defaults, when nothing explicit
is set:

| Objective | Default target |
| --------- | -------------- |
| `TalkTo` | where that NPC stands (its `NpcPlacementData`) |
| `ReachArea` | that area (no cell) |
| `KillCount` | its `Area` filter if it has one (no cell), else none |
| `CollectItem` | none (items are found, not placed) |

Explicit data on `QuestObjectiveData` (group **Marker target (optional)**) overrides the defaults. Set at most one of
Object / Marker / Cell:

| Field | Meaning |
| ----- | ------- |
| `TargetArea` | the area to look in; alone it points at that area (for a cell or marker it defaults to the objective's own area, ReachArea: its target) |
| `TargetObject` | an NPC id or chest id placed in the world (looked up in `TargetArea` if set, else in any area) |
| `TargetMarker` | an exit or travel-stop digit 1-9 in the area (doors, edges, docks): the middle cell of that marker |
| `TargetCell` | an area-local map cell, like NPC and chest placements; (-1, -1) = unset |

Examples: a `CollectItem` for a key kept in a chest: `TargetObject = "harbor_chest"`. "Go to the dock": `ReachArea`
with `TargetMarker = "5"` and `TargetArea = "village"`. Something in a spot of a field: `TargetArea` + `TargetCell`.

Checks: `QuestValidation` (shape: both X and Y, marker 1-9, only one of object/marker/cell), `ObjectiveTargets.Validate`
(against the world: the object exists in that area, the marker is in the map, the cell is in bounds; the guide logs
these with `GD.PushError` on first use) and `tools/check_scenes.py` (the same checks on the `.tres` files).

## Which way (`AreaGraph` and `ObjectiveGuidance`, Core)

- If the target has a **cell** and its area is loaded (the current area or a seamless neighbour), the marker is on the
  cell, gold.
- Otherwise the route is found on the **area graph**: every exit is a link (seamless join, walk-on edge, door) and so is
  every travel route (boat/cart stop), two-way. The fewest hops win (ties go to the earlier exit in the area data).
  The marker goes on the next exit towards the target, light blue: the join, the doorway, the dock or the building door.
- The route is followed **as far as the loaded areas go**: from the East Meadow to the Harbor the marker is already on
  the Village's boat stop, not on the road. With a wide exit, the cell nearest the player is used.
- Nothing to point at (no target, an area you are already in with no cell, no route): no marker or compass; the HUD
  line stays (set `HideLineWithoutTarget` on `ObjectiveHud` to hide it too).
- **Kills** with no explicit spot (no cell/marker/object) follow the **nearest living enemy** of that type in the loaded
  areas (and in the `Area` filter), so the marker walks you through the bandits; far away it points at the area.

## On screen (`ObjectiveGuide`, `ObjectiveMarker`, `ObjectiveHud`)

- **World marker**: a bobbing diamond with a tip, `MarkerHeight` (52 px) above the target's feet, on a top z layer
  (above the y-sorted level, below combat effects).
- **Compass**: when the marker is outside the viewport (inset by a 52 px margin), an arrow is clamped to that edge,
  pointing at it, with the distance in map tiles and, for an exit, what it is ("12 tiles  Dock to Harbor").
  The clamp is `CompassMath.Clamp` (Core, tested).
- **HUD line**: top right, above the toasts: `◆ Quest title: objective n/N`.
- Everything hides while a conversation is open, during a door or boat fade, and when dead. Existing quest sounds
  (start, progress, complete) already play on objective updates; tracking a quest plays the UI click.

## Adding tracking to new content

Usually nothing: `TalkTo`, `ReachArea` and `KillCount` with an `Area` just work. For `CollectItem` or special spots, fill
the **Marker target** group. For a new kind of travel (a cart), nothing changes here: any route in `WorldData.Routes` is
already a link in the graph.

## Known limits

- The marker follows enemies only for kills with no explicit spot, and only in loaded areas.
- The graph treats every exit as open (nothing is locked yet); chapter gating, when designed, should filter its links.
- Objectives of one quest are not ordered, so only one is shown at a time even when several have targets.
