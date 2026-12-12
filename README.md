# Iso-ARPG

A 2D isometric action RPG built in Godot 4.7 (.NET / C#).

## Layout

- `game/` — the Godot 4.7 .NET project (open this folder in the Godot editor)
- `game/docs/` — Godot-side docs (see the docs index below)
- `tools/` — helper scripts (`gen_gridwright_resources.py` copies the Gridwright 2x art out of the purchased zips and writes the TileSet and prop resources, `gen_placeholder_tiles.py` makes the old placeholder tiles, `gen_audio_resources.py` copies the sound and music files out of the downloaded packs and writes the audio resources, `check_scenes.py` statically checks scenes/resources)
- `CREDITS.md` — every asset, with license and attribution

## How the code is laid out

- `game/src/Core/` — engine-free game rules (`System.Numerics` only, no Godot types): iso math, map data and legend, Gridwright tile/sprite placement, character animation choice, combat, stats, items, inventory, loot, save format, event bus, quests, dialogue logic, crafting recipes and rules, the hunger meter and food rules, world objects, mouse aim and click-to-move decisions, objective guidance, audio logic (cues, crossfades, combat music, settings file), and the game shell's rules (pause reasons, save rules, menu flow, key bindings, display options). Covered by xUnit tests.
- `game/src/Data/` — `[GlobalClass]` Resources (`StatsData`, `ItemData`, `ItemDatabase`, `LootTableData`, `RarityData`, `AffixData`, `LootRulesData`, `RecipeData`, `RecipeLibraryData`, `EnemyData`, `AttackData`, `CharacterSpriteData`, `HungerData`, `SfxData`, `MusicData`, `AudioLibraryData`, `QuestData`, `DialogueData`, `NpcData`, `ChestData`, `PropData`, `PropSetData`, `AreaData`, `AreaExitData`, `WorldData`, `CreditsData`) edited in the Inspector. Sample `.tres` files are in `game/resources/`.
- `game/src/Nodes/` — thin Godot adapters: player, camera, level builder and area loader, combat components, enemies, items/pickups, inventory UI, journal, conversation box and toasts, quest tracker and objective guide, NPCs, chests and dialogue controller, click-to-move controller, crafting window and stations, hunger controller, save/load, the audio director (sound cues, music crossfades), and the game shell (main menu, pause menu, settings and credits screens, the settings autoload).
- `game/scenes/` — node trees. A `.tscn` is not generated from its `.cs`; Inspector values that differ from code defaults are saved on the scene or resource and override them.
- `game/data/maps/` — text maps (`test_map.txt` is the start area, the Village; `east_meadow.txt` its neighbour, joined to the Village's east side; `harbor.txt` the Harbor, reached by boat from the Village dock) that `LevelBuilder` turns into tiles, props, buildings, collision, nav, player start, enemy spawns and exit markers (legend in `game/docs/art-gridwright.md`; exits in `game/docs/phase5-open-world.md`). The areas and how their exits connect are in `game/resources/world/`.
- `game/art/gridwright/` — the purchased Gridwright 2x art (see `CREDITS.md`; don't redistribute).
- `game/audio/` — the free CC0 sound effects (`sfx/`) and music (`music/`) used by the sound cues and area tracks (see `game/docs/audio.md` and `CREDITS.md`).

Setting is medieval survival. World and characters use the Gridwright pixel-art packs (2x, to match the 64x32 tiles): the player is the knight, the Bandit uses the skeleton sheet (switch it in `resources/enemies/bandit.tres`). Still placeholder: item gems and icons, UI, the swing arc. Track any real asset in `CREDITS.md` before it goes in.

## Progress

Phases 1–4 of the plan are in, plus an F5/F9 quick save (now save v9, covering the whole world), and eight-direction Gridwright sprites for the player and the Bandit. Phase 5 is under way (see `game/docs/phase5-open-world.md`): data-driven areas with named exits, a second small area (East Meadow), save v2 with the current area and per-area state, seamless outdoor joins (travel layer 1): neighbouring areas stay loaded side by side on one grid, so you walk from the Village into the meadow with no load, and enemies path, see and chase across the border; and building doors (travel layer 3): the cottage, stone house and log cabin have small furnished interiors (Gridwright Isometric Interiors art) that you enter with E at the door and leave through the doorway, behind a short fade; and the boat commute (travel layer 2): E at the Village dock sails to the Harbor (a separate region in Gridwright Isometric Harbor art, credit required) and back, behind a fade with a "Sailing to …" card. Also in: the quest backbone (see `game/docs/quests-and-events.md`): an event bus, quests and chapters as data, a journal (J), quest toasts and save v3, with one placeholder test quest ("Clear the Harbor bandits"); and dialogue and NPCs (see `game/docs/dialogue.md`): dialogue graphs as data with quest/item/flag conditions and actions, non-hostile NPCs you talk to with E, a conversation box, flags in save v4, and a placeholder "Test Dockhand" on the Harbor pier that branches on the test quest and proves `TalkTo` objectives; and openable chests (see `game/docs/chests.md`) with persistent open state in save v5 (Village camp, East Meadow campfire, Harbor quay, inside the cottage). Sound and music (see `game/docs/audio.md`): sound cues for combat, footsteps, pickups, chests, doors, the boat, dialogue, quests and the UI, area music with crossfades, and saved volume sliders (free CC0 assets, credited in `CREDITS.md`). Objective tracking (see `game/docs/objective-tracking.md`): one quest is tracked (the newest, or pick one in the journal or cycle with T) and its objective gets a bobbing world marker, an edge-of-screen compass arrow with the distance in tiles, and a HUD line; objectives resolve to an area and cell (defaults or explicit data), and a target in another area points at the next exit (join, door or dock) via an area graph; the tracked quest is saved in save v6. Loot pass (see `game/docs/loot.md`): enemies use the same `StatsData` stats as the player; equipment drops roll a Common, Magic or Rare tier with random affixes (placeholder test affixes for now), shown as coloured names on the ground and affix lines in tooltips, applied to your stats when worn, and kept in save v7. Mouse control (see `game/docs/controls.md`): attacks aim at the cursor, left click walks (nav-mesh path), attacks, or walks to and uses NPCs, chests, items, doors and docks; Shift+click attacks in place; and combat music crossfades in while enemies are after you and back to the area music (where it left off) after a few quiet seconds. Crafting (see `game/docs/crafting.md`): data-driven recipes (inputs, output, optional station), a crafting window on C with have/need counts and a craft sound, an engine-free "near a station" check, and three placeholder test recipes (torch, campfire kit, flint hatchet) from firewood and flint; crafted items are normal bag items (no save change). Hunger (see `game/docs/hunger.md`): a meter that drains over about 10 minutes, food that restores it (bread +30, dried meat +50), a bar under the health bar with Peckish, Hungry and Starving warnings, starvation that drains health every 3 seconds once empty and can kill, the tooltip line "Restores N hunger", and the meter saved in save v8 (older saves start full); all numbers are first guesses in `resources/survival/hunger.tres`. Camp (see `game/docs/camp.md`): right-click a Campfire kit (crafted from firewood and flint) to set up a campfire at your feet (one camp at a time; a new kit moves it), press H near it to rest (heals, costs 15 hunger, 30 s cooldown) and save, and cook raw meat into roast or dried meat there with C (placeholder test recipes); camps are saved in save v9 (older saves have none); C, O, H and the F6/F7 debug keys are now blocked during conversations like I and J. Not yet: chapter gating, real quests, NPC content, locked chests, unique-enemy persistence and the debug overlay. Design notes and the backlog live in the Obsidian vault, not this repo.

## Docs

| Doc | Covers |
| --- | ------ |
| [phase2-world.md](game/docs/phase2-world.md) | How the level is built from a text map, the placeholder tiles, Y-sorting, the nav path probe (N) |
| [phase3-combat.md](game/docs/phase3-combat.md) | Combat rules, hit flow, hit-stop, enemy behaviour, tuning |
| [phase4-stats-items-loot.md](game/docs/phase4-stats-items-loot.md) | Stats, items, loot tables, inventory window, the first quick save |
| [phase5-open-world.md](game/docs/phase5-open-world.md) | Areas and exits, seamless joins, doors and interiors, the boat commute, run state and saves |
| [collision-layers.md](game/docs/collision-layers.md) | Physics layers for bodies, hitboxes and hurtboxes |
| [art-gridwright.md](game/docs/art-gridwright.md) | Gridwright art files, TileSet, the map legend, props and characters |
| [quests-and-events.md](game/docs/quests-and-events.md) | Event bus, quest and chapter data, journal (J), quest saves |
| [dialogue.md](game/docs/dialogue.md) | Dialogue graphs, NPCs, the conversation box, dialogue flags |
| [chests.md](game/docs/chests.md) | Openable chests, interact priority, persistent world objects |
| [audio.md](game/docs/audio.md) | Buses, sound cues, area and combat music, volume settings (O) |
| [objective-tracking.md](game/docs/objective-tracking.md) | Tracked quest (T), world marker, compass arrow, HUD line |
| [controls.md](game/docs/controls.md) | Mouse aim, click-to-move, click priority, click marker |
| [loot.md](game/docs/loot.md) | Shared enemy stats, rarity tiers, affixes, item rolls in saves |
| [crafting.md](game/docs/crafting.md) | Recipes, the crafting window (C), stations |
| [hunger.md](game/docs/hunger.md) | Hunger meter, food, starvation, debug keys (F6/F7), save v8 |
| [camp.md](game/docs/camp.md) | Placeable campfire, resting (H) and saving at camp, cooking, camps in save v9, keys blocked in conversations |
| [game-shell.md](game/docs/game-shell.md) | Main menu (start scene), pause menu (Esc), settings (volume, key rebinding, display), credits, pausing the world, the settings file |

## Controls

| Input | Action |
| ----- | ------ |
| WASD / arrow keys | Move (cancels a click move) |
| Space | Attack, aimed at the mouse cursor (falls back to the facing direction when the mouse isn't in use) |
| Left click | On the ground: walk there (hold to keep walking toward the cursor). On an enemy: walk into range and attack it (hold keeps attacking). On an NPC, chest, item, door or dock: walk there and use it like E. Ignored over UI, during conversations, fades, boat trips and death. See `game/docs/controls.md` |
| Shift + left click | Attack toward the cursor without moving |
| E | Interact: pick up the highlighted item; at a door or dock, use it; next to an NPC ("[E] Talk to ..."), talk; next to a closed chest ("[E] Open ..."), open it. Priority: pickup, then the door/dock you stand on, then the nearest NPC or chest |
| In a conversation | E / Enter / click continue or choose; 1-9 choose; Up/Down + E; Esc closes. The world is paused (enemies, hunger and timers stand still) and movement and attacks are blocked; saving is refused |
| Walk out of a room's doorway | Back outside, in front of the door |
| I | Inventory and equipment (Esc closes) |
| H | Rest at a nearby camp (heals, costs hunger, saves). Set a camp up by right-clicking a Campfire kit in the bag. See `game/docs/camp.md`. Does nothing during a conversation |
| C | Crafting window: recipes with have/need counts, a Craft button (Shift+click or "All" crafts as many as you can); recipes can need a nearby station (Esc closes). See `game/docs/crafting.md` |
| J | Quest journal: active and completed quests with progress; a Track button picks the tracked quest (Esc closes) |
| T | Cycle the tracked quest (its objective gets a world marker, an edge compass arrow and a HUD line) |
| Esc | Closes an open window first (bag, journal, crafting, conversation); otherwise opens the pause menu, which freezes the world (Resume, Settings, Save, Load, Quit to main menu, Quit). See `game/docs/game-shell.md` |
| O | Settings, opened straight from the game (the world freezes): volume, display and key rebinding, saved to `user://settings.cfg` (Esc goes back) |
| Walk along the east road | Into the East Meadow and back (seamless; the area name shows as you cross) |
| F5 / F9 | Quick save / quick load (`user://savegame.json`): area, player, loadout, defeated enemies and ground items in every visited area, quest progress, dialogue flags, opened chests, the tracked quest, the hunger meter, the camps you set up and each item's rarity and affixes (save v9); F5 is refused during a conversation |
| R | Restart after dying (a fresh run in the start area) |
| F6 / Shift+F6 / F7 | Hunger debug keys (debug builds only): lower hunger by 25 / empty it / refill it. See `game/docs/hunger.md` |
| N | Toggle the navigation path probe (debug; ignored in conversations and while paused) |
| Mouse wheel | Zoom |

## Build, tests and checks

Do not need the editor or a running game:

```sh
dotnet build game
dotnet test game/tests/Game.Core.Tests
python3 tools/check_scenes.py   # from the repo root; also checks item/loot sub-resources, that every item is in item_database.tres, areas, routes, quests/chapters, dialogues/NPCs, chests, audio, enemy stats/loot rules, recipes, hunger and the camp
```

`.uid` files next to scripts are Godot's and should be committed once the editor has created them.

The project now starts on the main menu (`scenes/menu/MainMenu.tscn`). The level is `scenes/levels/TestLevel.tscn`; the headless and screenshot tools run it by path, for example `Godot --headless --path game res://scenes/levels/TestLevel.tscn -- --probe` (see `game/docs/phase2-world.md`).
