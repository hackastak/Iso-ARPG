# Controls: keyboard, mouse aim and click-to-move (GD-19)

Diablo-style: WASD still works everywhere, and the left mouse button now moves, attacks and uses things. The decisions
are engine-free code in `src/Core/Pointer/` (tested in `tests/Game.Core.Tests/PointerTests.cs`); the adapters are
`Player` (aim, attack requests, click-move steering) and `ClickController` (`src/Nodes/Pointer/`, a node in the level
scene), plus `ClickMarker` (the ground ring).

## All controls

The keys below are the defaults. Every gameplay key can be changed in Settings (O, or Settings in either menu): see game-shell.md. The mouse buttons, Esc, Enter, Delete, Backspace, N and the modifier keys are fixed.

| Input | Action |
| --- | --- |
| WASD / arrow keys | Move. Cancels a click move |
| Space | Attack, aimed at the mouse cursor (see "Aim" for the fallback) |
| Left click on the ground | Walk there (nav-mesh path) |
| Hold left button | Keep walking toward the cursor |
| Left click on an enemy | Walk into range, then attack it until it dies (hold also keeps attacking) |
| Left click on an NPC, chest, item, door or dock | Walk there, then do what E would do there |
| Shift + left click (hold) | Attack toward the cursor without moving |
| E | Interact (unchanged: item, then the door/dock you stand on, then the nearest NPC or chest) |
| I / C / J / T | Inventory, crafting, journal, cycle the tracked quest |
| O | Settings (volume, display, key rebinding), straight from the game; the world freezes while it is open |
| Esc | Closes an open window (bag, journal, crafting) or the conversation first; with nothing open it opens the pause menu (the world freezes). In a menu it goes back one step. Fixed: it can't be rebound |
| H | Rest at a nearby camp: heals, costs some hunger, and saves (see camp.md). Right-click a Campfire kit in the bag to set up a camp |
| During a conversation | The world is paused. I, J, C, O and H do nothing (the dialogue box swallows them), and neither do F6 / Shift+F6 / F7 or N; E, Esc, Enter, 1-9 and F5 / F9 behave as in dialogue.md |
| While the pause menu or settings are open | The world is paused and the game ignores everything except the menu (mouse, Esc, O); F5 / F9 do nothing (the menu has Save and Load) |
| F5 / F9 / R | Quick save / quick load / restart after dying |
| F6 / Shift+F6 / F7 | Hunger debug keys, debug builds only (lower by 25 / empty / refill; see hunger.md) |
| N | Debug nav overlay: while it is on, left click is the path probe's and does nothing else. Ignored during conversations and while paused. Fixed: it can't be rebound |
| Mouse wheel | Zoom |

The `attack` action is now only Space (the left mouse button used to be bound to it); the left button is the
`pointer_primary` action. Both are in `project.godot`, and `InputSetup.EnsureDefaults()` adds `pointer_primary` and
removes a stale mouse binding from `attack` at start-up, so an editor with old settings in memory can't break them.

## Aim

Attacks aim at the cursor, treated as a point on the ground plane: the direction from the player's feet to it, with the
2:1 iso squash undone (`AimMath.Direction`), so aiming at a spot behaves exactly like walking toward it.

- The **hitbox and swing arc** use the exact direction (not snapped); the **sprite** snaps to the nearest of its 8
  facings (`AimMath.FacingIndex`; the knight has 8-direction sheets).
- **Aim assist:** if the cursor is on an enemy's body (anywhere along the vertical line from its feet up to head height),
  the swing aims at the enemy's feet, so pointing at a torso lands on the enemy instead of passing above it.
- A cursor within 6 ground px of the feet gives no direction; the swing then uses the facing.
- **Fallback to the facing direction** (`MouseAimTracker`): mouse aim is off until the mouse has moved or clicked once,
  so keyboard-only play never aims at a parked cursor. Once on, it stays on while the mouse moves, the player clicks, or
  the player attacks (attacking at a parked cursor keeps it alive), and lapses after `Player.MouseAimTimeout` seconds
  (default 6) of none of those. 0 means it never lapses once used. After a lapse, any mouse movement turns it back on.
- Click attacks and Shift+click aim at the clicked enemy / the cursor regardless.
- Gamepads have no bindings yet; a gamepad-only player has the facing fallback.

## What a left click means (priority)

`ClickResolver` hit-tests the cursor against everything clickable. Characters and chests are hit along a vertical line
from the feet up (radius 20 px, height 56 px for characters; see the exports on `ClickController`), items by a small
capsule, doors and docks by their floor cell (the iso diamond). Among everything the cursor is over, the best priority
wins, the nearest to the cursor among equals:

1. **Enemy** (alive): move into range and attack.
2. **Item** on the ground: walk to it and pick it up.
3. **NPC** you can talk to: walk up and talk.
4. **Chest** (closed): walk up and open it.
5. **Door or dock** cell: walk onto the cell and use it (same as standing on it and pressing E, including the boat trip).
6. Otherwise **ground**: walk to the cursor. A point off the nav mesh walks to the nearest reachable point.

Small and hostile things win over big and friendly ones, and floor cells are last, because they sit under everything.
Clicks use their own priority: they do not go through `InteractPriority` (that is E's). A clicked door is used even with
an item lying nearby (E would take the item first).

## Execution

`ClickExecutor` (Core) runs the intent each physics tick; `ClickController` supplies positions and walks:

- **Walking** follows a path from `NavigationServer2D.MapGetPath` (the level's baked nav map, the same one enemies chase
  on) through `PathFollower`: waypoints are consumed within 10 px (5 px for the last), the speed ramps down over the last
  28 px of a ground or door walk so the player stops where clicked, and the path is refreshed every 0.15 s when the goal
  moves (held button, moving target). The player is moved by setting `Player.ClickMoveDirection`; the existing movement
  code (acceleration, collisions, footsteps, stats) does the rest, so a click move is exactly as fast as WASD.
- **Attack range** is reach + 0.9 x hitbox radius of the equipped attack (about 44 px with the basic swing). The player
  stops there and swings every time the cooldown allows; the swing aims at the enemy's feet. If the enemy drifts past 1.25x
  the range the player follows again. A click on an enemy keeps attacking until it dies (`ClickAttackLocksTarget`; off =
  one swing per click).
- **Use range** is 0.85 x the NPC's `TalkRange` / the chest's `OpenRange`, half the pickup range for items, and 7 px from
  the cell centre for doors and docks (the feet must be in the cell).
- When the path runs out short of an NPC, chest or enemy (the nav mesh stops short of their bodies) the player closes the
  last 72 px straight at the target. If it still can't get in range for a second the click is dropped with "Can't reach that".
- A walk that makes no progress for 0.7 s (pushing into something) is cancelled.
- **Holding** the button re-reads the cursor every 0.06 s: over ground it keeps walking toward the cursor, over an enemy it
  attacks it, and moving the cursor from one target to another switches. After using something (a chat, a chest, an item,
  a door) the held button is ignored until released, so holding on an NPC doesn't talk again and again.
- **Shift + left button** swings toward the cursor without moving and cancels any click move.
- **WASD** cancels a click move at once; a button still held does nothing until it is released. Shift+click still swings toward the cursor while WASD is held.

Clicks are ignored: over any UI (the inventory, crafting, journal, the pause menu and settings, and the conversation box take them; checked with the
viewport's hovered control), while a conversation, door fade, boat trip or death is going on (and a click move is
cancelled when one starts), and while the debug nav overlay (N) is on.

## Click marker

`ClickMarker` draws a ring squashed onto the ground (two arcs, engine-drawn, no art) that shrinks and fades in 0.55 s:
cream on the ground, red on an enemy, light blue on something to use. A held button drops one every 0.25 s.

## Known limits

- Clicking the same enemy again while attacking it restarts nothing (it is the same intent); there is no visible target
  highlight or health bar beyond the enemy's own.
- Enemies and NPCs are picked by a fixed capsule, not their sprite pixels; very tall props in front of a character can
  steal or lose the click.
- The cursor ring of a click on unreachable ground is placed where you clicked, but the player walks to the nearest
  reachable point.
- No right-click skill yet; right click does nothing in the world.
