# Iso-ARPG

A 2D isometric action RPG built in Godot 4.7 (.NET / C#).

## Layout

- `game/` — the Godot 4.7 .NET project (open this folder in the Godot editor)
- `game/docs/` — Godot-side docs (collision layers, phase 2 world, phase 3 combat, phase 4 stats/items/loot, Gridwright art)
- `tools/` — helper scripts (`gen_gridwright_resources.py` copies the Gridwright 2x art out of the purchased zips and writes the TileSet and prop resources, `gen_placeholder_tiles.py` makes the old placeholder tiles, `check_scenes.py` statically checks scenes/resources)
- `CREDITS.md` — every asset, with license and attribution

## How the code is laid out

- `game/src/Core/` — engine-free game rules (`System.Numerics` only, no Godot types): iso math, map data and legend, Gridwright tile/sprite placement, character animation choice, combat, stats, items, inventory, loot, save format. Covered by xUnit tests.
- `game/src/Data/` — `[GlobalClass]` Resources (`StatsData`, `ItemData`, `ItemDatabase`, `LootTableData`, `EnemyData`, `AttackData`, `CharacterSpriteData`, `PropData`, `PropSetData`) edited in the Inspector. Sample `.tres` files are in `game/resources/`.
- `game/src/Nodes/` — thin Godot adapters: player, camera, level builder, combat components, enemies, items/pickups, inventory UI, save/load.
- `game/scenes/` — node trees. A `.tscn` is not generated from its `.cs`; Inspector values that differ from code defaults are saved on the scene or resource and override them.
- `game/data/maps/` — text maps (`test_map.txt`) that `LevelBuilder` turns into tiles, props, buildings, collision, nav, player start and enemy spawns (legend in `game/docs/art-gridwright.md`).
- `game/art/gridwright/` — the purchased Gridwright 2x art (see `CREDITS.md`; don't redistribute).

Setting is medieval survival. World and characters use the Gridwright pixel-art packs (2x, to match the 64x32 tiles): the player is the knight, the Bandit uses the skeleton sheet (switch it in `resources/enemies/bandit.tres`). Still placeholder: item gems and icons, UI, the swing arc. Track any real asset in `CREDITS.md` before it goes in.

## Progress

Phases 1–4 of the plan are in, plus an early F5/F9 quick save of the player, and eight-direction Gridwright sprites for the player and the Bandit. Phase 5 (event bus, scene transitions, full save/load, debug overlay) is not started. Design notes and the backlog live in the Obsidian vault, not this repo.

## Controls

| Input | Action |
| ----- | ------ |
| WASD / arrow keys | Move |
| Left mouse / Space | Attack |
| E | Pick up the highlighted item |
| I | Inventory and equipment (Esc closes) |
| F5 / F9 | Quick save / quick load (`user://savegame.json`) |
| R | Restart after dying |
| N | Toggle the navigation path probe (debug) |
| Mouse wheel | Zoom |

## Build, tests and checks

Do not need the editor or a running game:

```sh
dotnet build game
dotnet test game/tests/Game.Core.Tests
python3 tools/check_scenes.py   # from the repo root; also checks item/loot sub-resources and that every item is in item_database.tres
```

`.uid` files next to scripts are Godot's and should be committed once the editor has created them.
