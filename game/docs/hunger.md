# Hunger (save v8; the save is v9 now, see camp.md)

A hunger meter that drains while you play, food that refills it, and starvation that hurts (and can kill) once it is
empty. Everything is setting-agnostic. **Every number below is a first guess** to tune by feel: they all live in one
data file, `resources/survival/hunger.tres` (a `HungerData`, edited in the Inspector), and in each food's
`ItemData.HungerRestore`.

## How it plays

- The meter starts **full (100)** and drains steadily: a full meter lasts **10 real minutes** (about 1 point every
  6 seconds). It does not drain while you are dead, and it stands still while the world is paused: during a conversation and while the pause
  menu or settings are open (game-shell.md). The inventory, crafting and journal windows do not pause it.
- The level depends on the fraction of the meter left:

  | Level | When (defaults) | About how long after a full start | What you see |
  | --- | --- | --- | --- |
  | Well fed | 85 % and up | start to 1.5 min | gold bar; the optional bonus applies (none by default) |
  | Fed | 60 to 85 % | 1.5 to 4 min | brown bar |
  | Peckish | below 60 % | from 4 min | yellow bar, label, a small message ("You're getting peckish") |
  | Hungry | below 30 % | from 7 min | orange bar, label, a toast and message ("You're hungry: eat something soon") and a soft cue |
  | Starving | empty | from 10 min | red pulsing bar, a toast and message ("You're starving! You are losing health. Eat now") and the hurt sound |

  So there are three warnings, and about 3 minutes between the clear "Hungry" warning and the first damage.
- **Starvation:** while the meter is empty you lose **2 health every 3 seconds**; the first tick comes 3 seconds after the
  meter empties. It ignores armour and the half second of invulnerability after a hit (so it keeps ticking in a fight),
  flashes you and plays the hurt sound. From 100 health it takes about **150 seconds** of starving to die, which shows
  the normal "You starved / Press R to restart" screen. Eating anything with hunger in it stops it at once ("You are no
  longer starving").
- **Eating** (right-click food in the inventory, as before): the food's health and hunger both apply, each limited to what
  fits, and the message lists what you got: "Ate Bread (+20 health, +30 hunger)". It is used if it helps in
  **either** way (bread at full health still feeds you when you are hungry, and a hungry but unhurt player can eat).
  If it would do nothing, it is refused and **not used up**: "You're not hungry and already at full health" (or just
  "You're not hungry" / "Already at full health" for food that only feeds / only heals). The old health-only
  behaviour is kept.
- The tooltip gets a line "Restores 30 hunger" next to "Restores 20 health".

## The numbers (all first guesses)

`resources/survival/hunger.tres` (`HungerData`):

| Field | Default | Meaning |
| --- | --- | --- |
| `MaxHunger` | 100 | meter size; food values are on this scale |
| `MinutesFullToEmpty` | 10 | real minutes for a full meter to empty (drain per second = max / (minutes x 60)) |
| `PeckishBelow` | 0.6 | fraction of the meter below which you are Peckish |
| `HungryBelow` | 0.3 | below which you are Hungry (at most `PeckishBelow`) |
| `WellFedAtOrAbove` | 0.85 | at or above which you are Well fed; set above 1 to turn the tier off |
| `StarvationDamage` | 2 | health lost per tick when empty (0 = harmless) |
| `StarvationInterval` | 3 | seconds between ticks |
| `WellFedBonus` | empty | stat changes while Well fed (same `StatModifierData` as items), e.g. +5 % move speed. Empty = no bonus |

A bad combination (a Hungry threshold above Peckish, ...) is reported in the Output panel and the defaults are used.

Food (`ItemData`, new `HungerRestore` next to `HealAmount`):

| Item | Health | Hunger | Notes |
| --- | --- | --- | --- |
| Bread | +20 (unchanged) | +30 | 3 minutes of food; the starting kit's 3 loaves add about 9 minutes |
| Dried meat | +35 (unchanged) | +50 | 5 minutes |

A food can heal, feed or both; a Consumable with neither is flagged by `tools/check_scenes.py`. Eating past full wastes the
rest (nothing is stored above the maximum).

## Saving (v8)

`PlayerSaveData.HungerFraction` (0 to 1) is saved with the player, as a fraction so retuning `MaxHunger` keeps the
proportion. Older saves (v7 and before) migrate to **full hunger**, with a note in the log. Loading restores the meter
quietly (no warnings or events) and restarts the starvation timer, so loading a starving save gives a fresh 3 s before
the next tick. Out-of-range values are clamped and NaN means full. **R (restart)** starts a fresh run with a full meter.

## Debug keys

For testing without waiting 10 minutes. They only work in debug builds (the editor's Run button), never in an exported
release build, and can be switched off with the `DebugKeys` export on the Player's `Hunger` node.

| Key | Effect |
| --- | --- |
| F6 | Lower hunger by 25 (`DebugStep`); the warnings fire as you cross each level |
| Shift + F6 | Empty the meter (Starving right away; first damage 3 s later) |
| F7 | Refill the meter |

Nothing else uses F6 or F7 (a test checks `project.godot` and `InputSetup`). The keys are ignored while a conversation is open, like
the windows (camp.md).

## Code map

| Part | Where |
| --- | --- |
| Settings and levels | `Core/Survival/HungerSettings.cs` (`HungerSettings`, `HungerLevel`) |
| The meter | `Core/Survival/HungerState.cs`: `Tick(dt, paused)` returns the level change and starvation damage that came due; `Restore`, `Set`, `SetFraction`, `Reset` |
| Eating rules | `Core/Survival/FoodRules.cs` (`Evaluate` -> `FoodUse`) |
| Text | `Core/Survival/HungerText.cs` (level names, warnings, "Ate ..." message, tooltip line); `ItemText` adds the tooltip line |
| Unblockable damage | `HealthState.ApplyUnblockableDamage` and `Health.TakeUnblockableDamage` (no armour, ignores and doesn't start invulnerability, can kill) |
| Event | `HungerLevelChanged(Previous, Level)` on the EventBus (nothing subscribes yet) |
| Data | `Data/HungerData.cs` (`[GlobalClass]`), `ItemData.HungerRestore` |
| Node | `Nodes/Survival/HungerController.cs`, the `Hunger` child of `Player.tscn`; `Player.Hunger` |
| HUD | the bar under the health bar in `Nodes/UI/Hud.cs`; "You starved" death text |
| Eating | `PlayerInventory.UseSlot` |
| Save | `SaveGameData`/`SaveSerializer` v8, `SaveGame` |

Warnings reuse existing sound cues (`quest_progress` for Hungry, `player_hurt` for Starving and every starvation tick), so
no assets were added.

## Known limits

- The inventory, crafting and journal windows don't stop the drain; only death, conversations and the pause menu / settings do.
- Hunger is saved as a fraction only; the exact drain moment inside a starvation tick isn't (a load restarts the 3 s).
- Nothing refills the meter except eating. Cooking at a camp (camp.md) makes food, and resting there costs hunger
  (15 by default, never more than you have); it never restores it.
- Starvation damage shows no floating number (only the bar, the flash and the sound).
- Enemies don't get hungry; only the player has the meter.
- The well-fed bonus is switched on only by data (empty by default); it has a stat source named `hunger`.
- Loot tables and chest rewards don't favour food yet, so a long trek can run out of bread: tune the drain or the food
  drops together.
