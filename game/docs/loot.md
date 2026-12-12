# Loot pass: enemy stats, rarity tiers and affixes (save v7; the save is v9 now, see camp.md)

Three things changed together:

1. **Enemies use the same stats as the player.** Health, damage bonus, armour and move speed come from a `StatsData`
   resource through a Core `StatBlock`, so the same modifier pipeline works for both.
2. **Equipment drops roll a rarity and random affixes:** Common, Magic or Rare. All of it is data, and the rolling is
   in engine-free Core code with a seedable RNG.
3. **Each item keeps its roll:** in the bag, when worn, on the ground and in saves (save **v7**).

Everything stays setting-agnostic. The tier names are generic. The six shipped affixes are **placeholder test data**
(ids `test_*`, names ending in "(test)", numbers picked only to be visible in play). Replace or retune them once the
setting is chosen.

## Enemy stats

| Before | Now |
| ------ | --- |
| `EnemyData.MaxHealth` | `EnemyData.Stats` (a `StatsData`) > `MaxHealth` |
| `EnemyData.MoveSpeed` (px/s) | `EnemyData.Speed` (base px/s, like `Player.Speed`) x `StatsData.MoveSpeed` (1 = 100 %) |
| `Hurtbox.FlatReduction` (always 0) | removed; armour from `StatsData.Armor` (`Hurtbox.Armor` is set from the stat) |
| attack damage = `AttackData.Damage` | `AttackData.Damage` + `StatsData.Damage` (the same rule as the player) |

- `resources/stats/bandit_stats.tres`: MaxHealth 40, Damage 0, Armor 0, MoveSpeed 1. `bandit.tres` has `Speed` 95. So the
  bandit plays exactly as before: 40 health, 95 px/s, 8 damage per slash and no armour (a test checks this).
- `Enemy` builds `Enemy.Stats` (a `StatBlock`) from `EnemyData.BaseStats` (`Stats`, or 40/0/0/1 if `Stats` is empty).
  It then pushes max health, armour and top speed into its components whenever the stats change, as `Player` does.
  Buffs or elite modifiers can later go in as more sources with `Stats.SetSource("elite", ...)`.
- Core: `BaseStats` (the engine-free twin of `StatsData`) and `CombatantStats` (`MoveSpeedPx`, `AttackDamage`,
  `DamageTaken`) in `Core/Stats/BaseStats.cs`. The player's `AttackDamage` uses the same helper.
- `tools/check_scenes.py` fails if an `EnemyData` has no `StatsData` in `Stats` or still sets `MaxHealth`/`MoveSpeed`.

**New enemy type:** make a `StatsData` in `resources/stats/` and an `EnemyData` with `Stats` set to it and a `Speed`.

## Rarity tiers

`RarityData` resources in `resources/loot/rarities/`, listed in `resources/loot/loot_rules.tres` (`LootRulesData`):

| Tier | Id | Affixes | Weight (chance) | Name colour |
| ---- | -- | ------- | --------------- | ----------- |
| Common | `common` | 0 | 70 (70 %) | off-white |
| Magic | `magic` | 1-2 | 25 (25 %) | blue |
| Rare | `rare` | 3-4 | 5 (5 %) | gold |

The weights are a first guess, so tune them in the Inspector. A **plain item** (no roll) shows as the first tier with
0 affixes (Common). That includes every item from before this change, from chests, from quest rewards and the
starting kit.

## Affixes

`AffixData` resources in `resources/loot/affixes/`, listed in `loot_rules.tres`. Each one has a `Stat`, `Kind`
(Flat/Percent), `MinValue`..`MaxValue`, `Step` (rounding: 1 = whole numbers, 0.01 for move speed), `Weight` and
`Slots` (tick the equip slots it may roll on; none ticked = every slot).

Shipped placeholder affixes (TEST DATA):

| Id | Effect | Slots |
| -- | ------ | ----- |
| `test_keen` | +1-4 Damage | main hand, hands |
| `test_vital` | +5-20 Max health | any |
| `test_swift` | +3-8 % Move speed (flat 0.03-0.08 on the multiplier) | feet |
| `test_guarded` | +2-8 Armor | off hand, head, body, hands, feet |
| `test_brawn` | +1-2 Damage | any |
| `test_bulwark` | +5-15 % Armor (Percent) | off hand, head, body |

Each slot has at least 3 eligible affixes (a test checks this). A main-hand Rare gets 3 because only 3 can roll there.
When a slot has fewer eligible affixes than the tier asks for, it gets as many as there are.

## How a drop rolls (Core `LootRules`, `Core/Items/LootRules.cs`)

1. `LootTable.Roll` picks the items as before.
2. If the table has **`RollRarity`** on (`bandit_loot.tres` does; chest tables don't), each **equipment** drop rolls:
   - a tier, by weight (one `NextFloat`);
   - an affix count in the tier's min..max (`NextInt`);
   - that many affixes, picked by weight from the ones allowed in the item's slot, **without duplicates**. Each
     affix uses one `NextFloat` for the pick and one for its value (min..max, rounded to `Step`).
3. Common (0 affixes) gives no roll, so the item is plain. Non-equipment never rolls.

All randomness goes through `IRandomSource`. In tests, `new SeededRandom(seed)` gives the same rolls every time. In
game, `GodotRandom.Shared` is used.

## Applying affixes

An item instance is an `ItemStack(ItemId, Count, Roll)`. `Roll` is an `ItemRoll` holding the tier id and a list of
`RolledAffix(AffixId, Stat, Kind, Value)`. The rolled stat, kind and value are stored on the item, so retuning an affix
later never changes items that already exist.

- `Equipment` stores instances, not only ids. `Equipment.Modifiers()` gives each worn item's own `Modifiers` plus its
  affixes. They go into the player's `StatBlock` under the `"equipment"` source, so they follow the normal rule:
  (base + all Flat) x (1 + all Percent), then clamp.
- `Inventory` only merges stacks with the same id **and** an equal roll. Equip, unequip, swap, drop and pick-up all
  keep the roll.

## UI

- **Ground labels** are tinted with the tier's `NameColor`. Plain items use the Common colour.
- **Inventory/equipment slots:** rolled items get a 2 px border and a short name in their tier colour.
- **Tooltip:** the item name is on its own line in the tier colour. Then comes "Magic Equipment (Main hand)"
  ("Common ..." for plain gear), the item's own effects, then each **affix line** ("+3 Damage", "+12 Max health"),
  then the description. Text comes from `ItemText.Lines(def, count, roll, rules)`. Long text scrolls inside the
  details area; the window itself never changes size (see phase4-stats-items-loot.md, "Fixed size").
- The pick-up message adds the tier: "Picked up Iron sword (Rare)".

`LootRulesData.Shared` loads `res://resources/loot/loot_rules.tres` once and supplies the colours and names.

## Save v7

The new fields are optional, and a missing or `null` roll means a plain (Common) item:

```json
"inventory": [ { "slot": 2, "id": "iron_sword", "count": 1,
  "roll": { "rarity": "magic", "affixes": [
    { "id": "test_keen", "stat": "Damage", "kind": "Flat", "value": 3 },
    { "id": "test_vital", "stat": "MaxHealth", "kind": "Flat", "value": 12 } ] } } ],
"equipment": { "Body": "gambeson" },
"equipmentRolls": { "Body": { "rarity": "rare", "affixes": [ ... ] } },
"world": { "harbor": { "groundItems": [ { "id": "leather_boots", "count": 1, "x": 10, "y": 20, "roll": { ... } } ] } }
```

- `equipment` keeps its v6 shape (slot to id), so old readers and old saves line up. The rolls sit next to it in
  `equipmentRolls`.
- Stat and kind are stored **by name**. When loading, an affix with an unknown stat or kind, or a non-finite value,
  is skipped with a warning. A roll with no tier loads as a plain item. A roll on a non-equipment item is dropped.
- **Migration:** a v6 (or older) save goes through the usual steps and then to v7. Every item becomes Common, and
  nothing else changes.

## Files

| Area | Files |
| ---- | ----- |
| Core | `Core/Items/ItemRoll.cs`, `LootRules.cs`; `ItemStack.Roll`; roll-aware `Inventory`, `Equipment`, `ItemActions`, `ItemText`; `Core/Stats/BaseStats.cs`; `SaveGameData`/`SaveSerializer` v7; `GroundItem.Roll` in `WorldState` |
| Data | `RarityData`, `AffixData`, `LootRulesData`; `LootTableData.RollRarity`; `EnemyData.Stats`/`Speed`; `StatsData.ToCore` |
| Nodes | `Enemy` (stats), `Hurtbox` (no `FlatReduction`), `LootDropper`, `ItemPickup.Roll`, `PlayerInventory`, `LevelBuilder` ground items, `InventoryPanel`, `ItemSlotView`, `Player.AttackDamage` |
| Content | `resources/stats/bandit_stats.tres`, `resources/loot/loot_rules.tres`, `resources/loot/rarities/*.tres`, `resources/loot/affixes/test_*.tres` |
| Tests | `tests/Game.Core.Tests/LootRarityTests.cs` |

## Known limits

- Chest loot, quest rewards, dialogue gifts and the starting kit are always plain. To roll chest gear, turn on
  `RollRarity` for that loot table and wire `Chest` to `LootRules` the way `LootDropper` does.
- Item names don't change with affixes (no "Keen Iron sword of Vitality" yet). Only the colour and tooltip do.
- Affixes can only use the four existing stats. A new stat goes through the usual `StatId` steps first.
- One rules file for the whole game (`loot_rules.tres`). Per-enemy or per-area tier weights would be a next step.
- No item level or affix tiers yet: every drop rolls from the same ranges.
