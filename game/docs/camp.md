# Camp (GD-24, save v9)

A placeable campfire. You set it up from a kit in your bag, **rest** there (H) to heal and **save**, and **cook** food that
needs a campfire nearby. All numbers are data (`resources/survival/camp.tres`, a `CampData`); the rules are engine-free code in
`src/Core/Camp/` (tests in `tests/Game.Core.Tests/CampTests.cs` and `CampWiringTests.cs`). Setting-agnostic: swap the name, the
prop and the station id for a tent, a bedroll or a forge. Everything shipped here is **test data** (`test_*` ids, names ending in
"(test)") except the reused Dried meat, firewood and flint.

## Using it

1. Craft a **Campfire kit (test)** (C: 3 firewood + 2 flint; no station needed), or find one.
2. **Right-click the kit in the bag** (the inventory window, I). A campfire appears at your feet, the kit is used up, and the
   message says "Campfire set up. Press H near it to rest and save." It has no collision, so it never traps you.
3. **H near the fire** (within 96 px on the ground, the same radius as the crafting station) **rests**:
   - heals up to **100 %** of your maximum health (`RestHealFraction`),
   - costs **15 hunger** (`RestHungerCost`), never more than you have, so resting can't starve you,
   - starts a **30 s cooldown** (`RestCooldownSeconds`) for the next healing rest,
   - and **saves the game** (the same file as F5). The message reads "Rested at the campfire: +60 health, -15 hunger. Game saved".
4. Pressing H when there is nothing to heal ("Already well rested") or during the cooldown ("Not rested yet (13 s)") **still saves**,
   it just heals nothing and costs nothing. Far from a camp, H says "No campfire nearby" and does nothing.
5. **C near the fire** shows the cooking recipes as craftable ("Near: Campfire"; the cards say "Station: Campfire (near)").
6. Walking up to the fire shows a one-line hint ("Campfire: H to rest and save, C to cook"), at most every 6 s.

### One camp at a time

`MaxCamps` is 1: **setting up a second camp moves the first** (the old one disappears, the new kit is used up and not refunded,
the message says "Campfire moved here"). Raise `MaxCamps` in `camp.tres` to keep several; the oldest is removed once the limit is
exceeded. A camp is never picked up again (no refund): that is a later decision.

Setting one up is refused (the kit stays in the bag) while dead, during a door or boat transition, and during a conversation.
You can set one up anywhere you can stand, including inside buildings; there is no placement-validity grid yet.

## Cooking (TEST DATA)

Recipes with `StationId = "campfire"` (docs/crafting.md has the general rules). New items: `test_raw_meat` "Raw meat (test)" (a
material, stacks to 10; not edible) and `test_roast_meat` "Roast meat (test)" (a consumable: +25 health, +40 hunger).

| Recipe | Inputs | Output |
| --- | --- | --- |
| `test_roast_meat` "Roast meat (test)" | 1 Raw meat (test) | 1 Roast meat (test) |
| `test_dry_meat` "Dried meat (test)" | 2 Raw meat (test) | 1 Dried meat (existing item: +35 health, +50 hunger) |

Raw meat drops from the bandit loot table (weight 2, up to 2) and from `chest_supplies` (weight 2, 1-2), so the village camp chest,
the East Meadow chest and the harbor chest can give it. Nothing else changed in the loot tables.

## Data (`resources/survival/camp.tres`, `CampData`)

| Field | Default | What |
| --- | --- | --- |
| `StationId` | `campfire` | The crafting station id of a camp. Recipes with this `StationId` are cooked at a camp; a kit item whose `PlacesStation` equals it sets one up |
| `DisplayName` | Campfire | Used in messages |
| `StationRadius` | 96 | Ground px within which crafting and resting work |
| `Prop` | `props/gridwright/campfire.tres` | The animated Gridwright campfire (already in the repo and credited), without its collision |
| `MaxCamps` | 1 | How many camps exist at once |
| `RestHealFraction` | 1.0 | Share of maximum health one rest restores |
| `RestHungerCost` | 15 | Hunger spent by a rest that heals |
| `RestCooldownSeconds` | 30 | Wait before the next rest heals again (saving is always allowed) |

All first guesses. `CampData.ToSettings()` rejects nonsense (a bad edit logs an error and falls back to the defaults);
`tools/check_scenes.py` checks the same numbers statically. A kit is any `ItemData` with `PlacesStation` set (today only
the camp's id is valid; check_scenes flags any other).

## How it is built

| Piece | Where |
| --- | --- |
| Settings (validated) | `Core/Camp/CampSettings.cs` |
| Rules: `Rest(...)`, `CheckPlace(...)`, `TickCooldown(...)` | `Core/Camp/CampRules.cs` (`RestResult`, `RestKind`, `PlaceBlock`) |
| Messages | `Core/Camp/CampText.cs` |
| A camp's place (area id + area-local px) | `Core/Camp/CampSpot.cs`; kept in `WorldState.Camps` (`PlaceCamp` trims to `MaxCamps`) |
| Kit items | `ItemDef.PlacesStation` / `ItemData.PlacesStation`, `ItemActions.UsePlaceable`, a tooltip line "Right-click to set it up here" |
| Events | `CampPlaced(AreaId)`, `RestedAtCamp(AreaId, Healed)` on the bus (nothing subscribes yet) |
| Data | `Data/CampData.cs` (`[GlobalClass]`), `resources/survival/camp.tres` |
| The camp node | `Nodes/Camp/CampSite.cs`: a `CraftingStation` (group "crafting_stations") plus a non-blocking `PropInstance` for the picture |
| Player actions | `Nodes/Camp/CampController.cs`, the `Camp` child of `Player.tscn`: `TryPlace` (called by `PlayerInventory.UseSlot`) and `TryRest` (H) |
| In the world | `LevelBuilder.PlaceCamp(...)` records the spot and respawns the camp nodes; `SpawnArea` spawns each area's camps, so loads, area swaps and seamless joins bring them back |
| Input | action `rest`, key H (`InputSetup.Rest`, `project.godot`) |

Resting heals through `Health.Heal`, spends hunger through `HungerController.Drain`, then calls `SaveGame.Save(message)` (the node
is found by the `save_game` group). Sounds reuse existing cues (`craft_item` when you set up camp, `quest_complete` for a healing
rest, `ui_click` for a save-only rest): no new assets, so `CREDITS.md` is unchanged.

## Saving (v9)

`SaveGameData.Camps`: a list of `{ "area": "village", "x": 123.5, "y": -40.25 }`, positions in that area's own pixels (like ground
items), written on every save (F5 or a rest) from `WorldState.CampsToSave()`. Loading restores them before the area is rebuilt
(`WorldState.FromSave(..., camps)`), so the camp is back where you left it with its crafting station. **v8 saves migrate with no
camps** (a note in the log). Broken entries (no area, non-finite position) are skipped; a camp in an area that no longer exists
stays in the save but is never spawned.

## Keys blocked during a conversation

`ConversationInput.BlockedActions` (`Core/Interaction`) lists the actions the dialogue box swallows: **I, J, C, O and H** (the
inventory, journal, crafting, settings and rest). The box already did this for I and J; C and O leaked through before. The
hunger debug keys **F6 / Shift+F6 / F7** are raw keys, so `HungerController` ignores them while a conversation is open, and
`CampController` checks the same for H and for setting up a camp (a right-click in the bag during a conversation is refused too).
E, Esc, Enter, 1-9 and the movement keys belong to the conversation; F5 passes (saving itself is refused during a
conversation), F9 passes (loading is allowed). N (the debug nav overlay) is a raw key too: `PathProbe` ignores it during a
conversation and while paused. The world is paused during a conversation as well (game-shell.md).

## Known limits

- No day/night or time-of-day system: resting is instant, there is no sleeping through time.
- Resting is allowed with enemies nearby (no combat check); the 30 s cooldown and the hunger cost are the only brakes.
- A camp can't be picked up or destroyed, and a replaced kit isn't refunded.
- The map's own decorative campfires (letter `x`, for example in East Meadow) are plain props, not camps.
- The camp has no light, no ambient sound and no menu; H is the only action and always also saves.
- Kits only place the camp; `PlacesStation` is ready for other stations later but `CampController` only knows the one.
