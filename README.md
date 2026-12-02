# Iso-ARPG

A 2D isometric action RPG built in Godot 4.7 (.NET / C#).

## Layout

- `game/` — the Godot 4.7 .NET project (open this folder in the Godot editor)
- `game/docs/` — Godot-side docs (collision layers, phase 2 world, phase 3 combat, phase 4 stats/items/loot)
- `docs/` — design notes and documentation (not added yet)
- `art-source/` — source art files (not added yet)
- `tools/` — helper scripts (`gen_placeholder_tiles.py` makes the placeholder tiles, `check_scenes.py` statically checks scenes/resources)
- `CREDITS.md` — every asset, with license and attribution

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

## Tests and checks

From `game/tests/Game.Core.Tests`: `dotnet test` (engine-free core). From the repo root:
`python3 tools/check_scenes.py` (static scene/resource check).
