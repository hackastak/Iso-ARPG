# Crafting (GD-20)

Recipes are data. A recipe turns some items from your bag into another item, optionally only near a crafting station.
The rules are engine-free code in `src/Core/Crafting/` (tests in `tests/Game.Core.Tests/CraftingTests.cs` and
`ShippedCraftingTests.cs`); the Godot side is thin: `RecipeData` / `RecipeLibraryData` resources, a `CraftingPanel`
window and a `CraftingStation` marker node. Setting-agnostic: names and items are all data.

## Using it

- **C** opens and closes the crafting window (Esc closes it too). It sits on the left, so it can be open next to the
  inventory (I) and the journal (J). The game keeps running while it is open.
- Each recipe card shows what it makes, its inputs as **have/need** counts (green = enough, red = short), and the
  station it needs, if any ("Station: Campfire (near)" / "(not near)").
- A card is dimmed and its buttons disabled when you can't craft it right now. Missing materials show in red; "Bag is
  full" shows when the result wouldn't fit.
- **Craft** makes one. **Shift+click Craft**, or the **All xN** button, makes as many as your materials and bag room
  allow, in one step. A craft shows "Crafted Torch (test) x2" and plays the `craft_item` sound.
- Hover a card to see the output item's tooltip (stats, stack size) and the recipe description.
- The window shows "Near: Campfire" or "No crafting station nearby" at the top and refreshes by itself when you walk
  up to or away from a station, or when your bag changes.

## Data

| Resource | Where | What |
| --- | --- | --- |
| `RecipeData` | `resources/crafting/recipes/<id>.tres` | `Id`, `DisplayName`, `Description`, `Inputs` (list of `RecipeIngredientData`: `Item` + `Count`), `Output` (`ItemData`) + `OutputCount`, `StationId`, `Unlocked` |
| `RecipeIngredientData` | sub-resource of a recipe | `Item` (must be in `item_database.tres`) and `Count` |
| `RecipeLibraryData` | `resources/crafting/recipe_library.tres` | the ordered list of every recipe; the panel shows them in this order |

- **StationId** empty = craft anywhere. Otherwise it must equal the `StationId` of a `CraftingStation` near you.
- **Unlocked** defaults to true. An unticked recipe is hidden. Nothing unlocks recipes yet; there is no gating logic on
  purpose (the field is reserved for later, for example learning a recipe from a book or NPC).
- The output is a **plain item** (no rarity roll). Crafted equipment is therefore Common, with no random affixes.
- Inputs are consumed **by item id** from the bag (last slots first, like `Inventory.Remove`), whatever their roll. Don't
  use rolled gear as an ingredient until crafting grows a rule for it.
- `RecipeLibraryData.Build()` validates (`RecipeValidation`): unknown items, counts below 1, no inputs, an input listed
  twice and duplicate ids are logged and that recipe is skipped, so one bad entry can't break the window.
  `tools/check_scenes.py` and the tests check the same things statically.

**New recipe:** make the output item (and add it to `item_database.tres`), make a `RecipeData` with its inputs and
output, then add it to `recipe_library.tres`. No code.

## Core rules (`CraftingRules`)

| Call | What it does |
| --- | --- |
| `Check(recipe, bag, stations, times)` | `Ok`, or why not, checked in this order: `Locked`, `Invalid` (bad data, or `times < 1`), `MissingStation`, `MissingInputs`, `NoRoom` |
| `CanCraft(...)` | `Check == Ok` |
| `Craft(recipe, bag, stations, times)` | All or nothing. Tries the whole thing on a copy of the bag (`Inventory.Clone`) and only if the output fits copies it back (`CopySlotsFrom`, one `Changed` event). On any failure the bag is untouched |
| `MaxCraftable(...)` | The most crafts possible now, limited by the scarcest input and by room (capped at 9999). 0 if the first craft is impossible |
| `Evaluate(recipes, bag, stations)` | Every **unlocked** recipe, in order, with its result, max count and have/need per input (what the panel draws). Not-yet-craftable ones are included so they can be greyed out |
| `Available(recipes, bag, stations)` | Only the recipes `CanCraft` right now |

Room is counted **after** the inputs are used up: a full bag can still craft if consuming the inputs frees a slot (for
example 2 firewood + 2 flint in two slots, crafting an unstackable hatchet).

`ItemCrafted(RecipeId, ItemId, Count)` is published on the event bus after each craft. It is not an `ItemPickedUp`, so
crafting doesn't play the pickup sound and doesn't count toward "collect" quest objectives (nothing subscribes to
`ItemCrafted` yet).

## Stations

A **station** is a `CraftingStation` node (`src/Nodes/Crafting/CraftingStation.cs`, a plain `Node2D`, in the
"crafting_stations" group) with a `StationId` (for example `campfire`) and a `Radius` in ground pixels (default 96).
It has no collision and no art; put it where the player should stand near and pair it with a prop for the picture.

`CraftingStation.NearbyIds(tree, feet)` collects every station and Core `StationProximity.Near` returns the ids whose
radius reaches the player's feet. Distance is measured on the ground (the iso 2:1 squash is undone, as for item
pickup). The panel polls this four times a second while it is open and passes the id set to `CraftingRules`.

The shipped station is the **campfire**: `CampSite` (a `CraftingStation` subclass) is spawned when you set up a camp from a
Campfire kit (right-click it in the bag), with `StationId = "campfire"` and the default 96 px radius. See camp.md. For another
station, add a `CraftingStation` node under the level in the editor and give a recipe the same `StationId`.

## Starter recipes (TEST DATA)

Placeholder recipes and items, all ids `test_*` and names ending "(test)". The first three use only the existing firewood
and flint and work anywhere; the two cooking recipes need a campfire nearby (camp.md):

| Recipe | Inputs | Output |
| --- | --- | --- |
| `test_torch` "Torch (test)" | 1 firewood + 1 flint | 2 Torch (test) (material, stacks to 10) |
| `test_campfire_kit` "Campfire kit (test)" | 3 firewood + 2 flint | 1 Campfire kit (test) (material, stacks to 5; right-click it in the bag to set up a campfire, see camp.md) |
| `test_flint_hatchet` "Flint hatchet (test)" | 2 firewood + 2 flint | 1 Flint hatchet (test) (main hand, +5 damage, Common) |
| `test_roast_meat` "Roast meat (test)", **station: campfire** | 1 Raw meat (test) | 1 Roast meat (test) (food: +25 health, +40 hunger) |
| `test_dry_meat` "Dried meat (test)", **station: campfire** | 2 Raw meat (test) | 1 Dried meat (the existing food) |

The item icons are the usual placeholder gems and short names (Tch, Kit, Hat).

## Sound

The `craft_item` cue (`CueIds.CraftItem`) is a random pick of Kenney "RPG Audio" `chop.ogg` and `metalLatch.ogg` (CC0,
already credited in `CREDITS.md`; two more files from that pack), on the UI bus at -3 dB. `tools/gen_audio_resources.py`
vendors the files and rebuilds `audio_library.tres`. The window itself reuses `inventory_open` / `inventory_close`.

## Saves

No save change: crafted items are ordinary bag items (saves store them like any other item), and recipes have no saved
state because nothing unlocks them yet.

## Known limits

- The campfire is the only station that ships, and it exists only after you set up a camp (camp.md).
- No recipe unlocking, categories, search or crafting time.
- Inputs match by item id only (no "any wood" groups, no minimum rarity).
- The panel doesn't scroll to keep a hovered card in view and has no gamepad navigation.
- Crafted items can't be named or rolled; crafted equipment is always Common.
