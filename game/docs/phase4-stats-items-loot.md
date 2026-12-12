# Phase 4: stats, items, loot, inventory (and quick save/load)

Everything is data: stats, items and loot tables are Resources you edit in the Inspector. The rules (stat maths,
stacking, equipping, loot rolls, save format) live in engine-free `src/Core` and are unit-tested; the Godot nodes only
connect them to input, UI and the scene.

## Controls

| Key | Action |
| --- | ------ |
| E | Pick up the highlighted item on the ground (the nearest one within ~44 px; its label shows `[E]`) |
| I | Open / close the inventory window (Esc also closes it) |
| F5 | Quick save to `user://savegame.json` |
| F9 | Quick load (reloads the level, then restores the player) |

In the inventory window: **left-click** an item to pick it up, then left-click another slot to move / merge / swap it,
or an equipment slot to equip it. **Right-click** a bag item to use it (equip gear, eat food) or an equipment slot to
take it off. **Shift + left-click** drops the whole stack on the ground. The game keeps running while it is open.

New input actions (`inventory`, `interact`, `quick_save`, `quick_load`) are in `project.godot` and, as a fallback, in
`InputSetup.EnsureDefaults()`.

## Stats

`Core/Stats/StatBlock.cs`: four stats (`StatId`): **MaxHealth**, **Damage** (flat bonus on every attack),
**Armor** and **MoveSpeed** (a multiplier on the body's own `Speed`, 1 = 100 %). Enemies use the same stats since the
loot pass (`EnemyData.Stats`, see loot.md).

Final value = (base + all Flat modifiers) x (1 + all Percent modifiers), clamped (max health >= 1, armour >= 0,
move speed 0.2..3). Modifiers come from named sources; equipment is the `"equipment"` source and is rewritten as a
whole whenever gear changes.

- **Armour:** damage taken x `100 / (100 + armour)` (`DamageCalc.ArmorMultiplier`): 25 armour = -20 %,
  100 = -50 %. Applied in `Hurtbox.ReceiveHit` via the new `Hurtbox.Armor` property.
- **Max health from gear:** gaining max health heals by the gain; losing it removes the same amount but never kills
  (`HealthState.SetMax`).
- **Base stats:** `resources/stats/player_base.tres` (`StatsData`), assigned to `Player.BaseStats`. Its MaxHealth
  replaces the Health node's MaxHealth. `Player.Speed` stays where it was; the MoveSpeed stat multiplies it.

## Items

- `ItemData` (one `.tres` per item in `resources/items/`): `Id` (stored in saves; don't rename once saves exist),
  name, description, `Category` (Material / Consumable / Equipment), `Slot` (MainHand, OffHand, Head, Body, Hands,
  Feet), `MaxStack`, `HealAmount`, `HungerRestore` (hunger.md), `Modifiers` (a list of `StatModifierData`: stat, Flat/Percent, value), and a
  placeholder `IconColor` + `ShortName`.
- `ItemDatabase` (`resources/items/item_database.tres`) lists every item. Saves store ids and use this to find the
  item again. `tools/check_scenes.py` fails if an item `.tres` is missing from it.
- Core: `ItemDef` / `ItemCatalog` (id -> item), `Inventory` (24 slots, stacking, move/merge/swap),
  `Equipment` (one item per slot), `ItemActions` (equip from bag with swap-back, unequip into bag, consume).

Sample items (medieval survival): bread, dried meat (food: they heal and restore hunger, see hunger.md); firewood, flint (materials, used as crafting inputs, see crafting.md); rusty sword,
iron sword (main hand), wooden shield (off hand), leather cap, gambeson, leather gloves, leather boots; and three test
crafting outputs: Torch (test), Campfire kit (test), Flint hatchet (test) (see crafting.md).

The player starts with 3 bread and a leather cap in the bag (`Player.tscn` > Inventory > StartingItems).

## Random drops

(Rarity tiers and random affixes on equipment drops came later, in the loot pass. See loot.md.)

`LootTableData` (`resources/loot/bandit_loot.tres`, assigned to `bandit.tres` > Loot): `Rolls`, `NothingWeight`
and weighted entries (item, weight, min/max count). Each roll picks one entry with probability
weight / (NothingWeight + sum of weights), or nothing. The bandit table rolls twice with NothingWeight 6 out of a total
of 22.5, so a bandit drops nothing only about 7 % of the time, and each roll has about a 27 % chance (6 / 22.5) of
being a piece of gear.

On death, `Enemy` calls `LootDropper.Drop`, which rolls the table (Core `LootTable`) and scatters `ItemPickup`
scenes (`scenes/items/ItemPickup.tscn`: a bobbing coloured gem with a name label) around the body.

Pickups use no physics layer: `PlayerInventory` searches the `pickups` group for the nearest one in range each physics
tick (few pickups, so this is cheap), highlights it and takes it on E. If the bag is full, the rest stays on the ground.

## Inventory window

`InventoryPanel` (built in code, a child of the HUD) shows the six equipment slots, the 24-slot bag, final stats
(health, damage per swing, armour with its % reduction, move speed) and the details of the hovered or held item.
`ItemSlotView` draws one slot. Clicking the window never reaches the attack input, because GUI controls consume the
click before `_UnhandledInput`.

**Fixed size:** the window is always `InventoryPanel.WindowSize` (440 x 380 px), whatever item is hovered or selected.
The item details under the slots (kind, effects, affixes, description) sit in a fixed-height `ScrollContainer`
(`DetailsSize`, 264 x 124 px including the name line): longer text, such as the Campfire kit (test) description or a
Rare item with four affixes, scrolls inside it with the mouse wheel and never resizes the window or moves the slot
grid. The name line is cut off with "..." if it is too long, and the stats column is clipped. When the mouse leaves an
item the details keep showing the last hovered or selected item (until the window is closed and opened again).
Changing the size means changing those two constants; the window is centred, so it grows evenly if you do.

## Save and load (early part of phase 5)

`SaveGame` node in `TestLevel.tscn`. F5 writes JSON (System.Text.Json, camelCase; `version: 9` now) to
`user://savegame.json` (on macOS: `~/Library/Application Support/Godot/app_userdata/game/savegame.json`).
This first version (v1) saved only the player's position, current health, bag slots and equipment. F9 reloads the level
and then restores the saved state. Later versions added the area and per-area state (v2), quests (v3), dialogue flags
(v4), opened chests (v5), the tracked quest (v6), item rolls (v7), hunger (v8) and camps (v9); see the saves sections of
phase5-open-world.md, quests-and-events.md, loot.md, hunger.md and camp.md.

The format and restore rules are in `Core/Save/SaveSerializer.cs` and tested: unknown item ids are skipped, too-large
stacks are split, gear in the wrong slot goes into the bag, and newer/broken files are rejected with a message.
Saving while dead is refused.

**Saved since phase 5 (v2):** the current area, and per area the defeated enemies and items on the ground
(see phase5-open-world.md, Run state and saves).

## Files

| Area | Files |
| ---- | ----- |
| Core | `Core/Stats/StatBlock.cs`, `StatText.cs`; `Core/Items/ItemDef.cs`, `Inventory.cs`, `Equipment.cs`, `ItemActions.cs`, `ItemText.cs`, `LootTable.cs`; `Core/Save/SaveGameData.cs`, `SaveSerializer.cs`; `DamageCalc.ArmorMultiplier`, `HealthState.SetMax/SetCurrent` |
| Data | `StatsData`, `StatModifierData`, `ItemData`, `ItemDatabase`, `LootTableData`, `LootEntryData`; `EnemyData.Loot` |
| Nodes | `Items/PlayerInventory.cs`, `ItemPickup.cs`, `LootDropper.cs`, `GodotRandom.cs`; `UI/InventoryPanel.cs`, `ItemSlotView.cs`; `SaveGame.cs`; changes in `Player`, `Enemy`, `Health`, `Hurtbox`, `Hud`, `InputSetup` |
| Content | `resources/stats/player_base.tres`, `resources/items/*.tres`, `resources/loot/bandit_loot.tres`, `scenes/items/ItemPickup.tscn` |
| Tests | `tests/Game.Core.Tests/StatsTests.cs`, `InventoryTests.cs`, `LootAndSaveTests.cs` |

## Adding things

- **New item:** FileSystem > New Resource > ItemData, save in `resources/items/`, give it a unique `Id`, then add it
  to `item_database.tres` > Items. Add it to a loot table's Entries to make it drop.
- **New stat:** add it at the end of `StatId`, give it a name in `StatText.Name`, a clamp in `StatBlock.Clamp` if
  needed, a field in `StatsData`, and use it in `Player.ApplyStats`.
- **Loot for another enemy:** new LootTableData, assign it to that EnemyData's Loot.
