# Game shell: menus, pause, settings, credits

The first part of the game shell (backlog "Game shell and polish"): a main menu, a pause menu, a settings screen, a credits screen,
and a world that freezes for menus and conversations. Death and respawn, gamepad support and export builds are later items.
Engine-free rules are in `src/Core/Shell/` (tests: `ShellTests.cs`, `ShellWiringTests.cs`); the Godot parts are in `src/Nodes/Shell/`.

## Flow

```
start -> MainMenu --New game--> TestLevel (fresh)
                  --Continue--> TestLevel + the save, loaded
                  --Settings / Credits--> the same screens as in the game
TestLevel --Esc--> pause menu --Resume / Settings / Save / Load / Quit to main menu / Quit
          --O----> settings directly (world frozen)
```

The project's main scene is `scenes/menu/MainMenu.tscn` (`MainMenu`, built in code). The level is still
`scenes/levels/TestLevel.tscn`; tools that used the main scene (`--probe`, `--shot`) must name it (phase2-world.md).

## Main menu

Buttons come from `ShellMenus.MainEntries`: **New game, Continue, Settings, Credits, Quit**.

- **Continue** is greyed out when there is no save file, or it can't be read (then a line says so and the Output panel has the reason). It
  reads `user://savegame.json` with `SaveGame.TryRead`, queues it with `SaveGame.QueuePending` and loads the level; the level's
  `SaveGame` applies it exactly like F9 does after its scene reload.
- **New game** loads the level fresh and **never touches the save file**: the old save stays on disk until the player saves in the new game
  (F5, resting at a camp or the pause menu's Save), and that save replaces it. Because of that, **when a save exists New game asks first**
  ("Start a new game? Your saved game is kept until you save in the new one ..."). With no save it starts at once. (Chosen over "always
  wipe" or "separate slots": nothing is lost by a misclick, and there is still only one slot until save slots are built.)
- **Esc** goes back from Settings, Credits or the confirmation. Quit closes the game.
- Arriving at the menu clears any pause left over from a level (`GamePause.Reset`) and fades out the level's music (the audio director
  is an autoload and would play on). The menu itself has no music.

## Pausing the world

`GamePause` (`Nodes/Shell`) wraps `SceneTree.Paused` with **reasons** (`PauseReason`: `Menu`, `Conversation`; the set is `Core/Shell/PauseState`).
The tree is paused while any reason holds, so a conversation ending can't unpause an open pause menu. Rules of thumb:

- Pausing sets `Engine.TimeScale` back to 1 (a hit-stop in progress can't finish while its node is paused).
- Everything that must keep working while paused has `ProcessMode = Always`: the `PauseMenu` layer, the `DialoguePanel`, the HUD's message
  line, the `AudioDirector` (autoload), `GameSettings` (autoload) and `SaveGame`. Everything else (player, enemies, hunger, camp, click
  control, tweens made by those nodes, physics, the debug overlay) inherits "pausable" and stands still. Paused nodes get no input at all.
- `SceneTree.Paused` survives `ReloadCurrentScene` and scene changes, so whoever sets a reason releases it in `_ExitTree`
  (`PauseMenu`, `DialogueController`), and the main menu resets all reasons.
- A message shown from the pause menu (the Save result) is on the HUD's message label, which is "always", and the menu shows the same
  line under its buttons (`Hud.LastMessage`).

### Conversations

`DialogueController.Start` sets the `Conversation` reason and the end of the session (or the node leaving the tree) clears it. While a
conversation is open enemies, hunger drain, camp cooldowns and animations freeze, and the box (E, Enter, 1-9, Up/Down, click, Esc) works.
`HungerController`'s own "paused during a conversation" check stays as a second guard.

### Keys during a conversation and while paused

- Windows and camp (I, J, C, O, H): swallowed by the dialogue box (`ConversationInput.BlockedActions`, unchanged).
- The raw keys that aren't actions are checked by their own nodes: F6/F7 (`HungerController`) and **N** (`PathProbe`: ignored when a
  conversation is open **or** the tree is paused).
- F5 is refused during a conversation (`SaveRules`), F9 still loads (`SaveGame` is "always"). While the pause menu or settings are up
  `SaveGame` ignores F5/F9 (the menu has Save and Load; rebinding a key to F5 in Settings works because the settings screen reads keys
  before the game).
- Esc in a conversation closes it and is consumed, so it doesn't also open the pause menu.

## Pause menu (Esc)

`PauseMenu` is a `CanvasLayer` (layer 60) and the **first child of the `Hud`**. Godot offers unhandled input to later nodes first, so the
inventory, journal and crafting windows (which close on `ui_cancel`) take Esc before the pause menu does: **Esc closes open windows
first, and the next Esc opens the menu**. Esc is the `ui_cancel` action and is not rebindable.

Buttons (`ShellMenus.PauseEntries`): **Resume, Settings, Save, Load, Quit to main menu, Quit.**

- **Save** calls the same `SaveGame.Save()` as F5, so the refusals are the same (`SaveRules`: dead, travelling, conversation) and the
  result line (saved, or why not) is shown under the buttons. Resting at a camp, F5 and this button all use that one rule.
- **Load** is greyed out when there is no readable save. Load, Quit to main menu and Quit ask "Progress since your last save is lost."
  first (Yes / No; Esc cancels).
- **Settings** opens the settings screen; Esc or Back returns to the menu. Pressing **O** in the game opens the same screen directly;
  Esc or O then goes straight back to the game (`PauseFlow` decides, tested).
- Quit to main menu fades the music out and changes scene.

## Settings screen

One screen (`SettingsScreen`, built in code, three tabs) shared by the main menu and the pause menu. Everything applies at once and is saved
at once.

| Tab | What | Stored in `user://settings.cfg` |
| --- | --- | --- |
| Sound | Master, Music, Sound effects sliders (the old O window moved here; `AudioDirector` applies and saves them) | `[audio]` `master`, `music`, `sfx` |
| Display | Window mode (Windowed, Fullscreen, Borderless window) and Vertical sync | `[display]` `window_mode="windowed"`, `vsync=true` |
| Controls | Rebind the gameplay keys; Reset keys to defaults | `[input]` `<action>="primary,secondary"` (physical keycodes) |

**O**: the standalone sound window is gone (`AudioOptionsPanel` deleted). O (the `options` action, rebindable) now opens this screen, with
the world frozen.

### The settings file

`user://settings.cfg` (`UserSettingsStore.Path`; on macOS `~/Library/Application Support/Godot/app_userdata/game/settings.cfg`) is separate
from the save (`user://savegame.json`), so the save format and its version are untouched. `SettingsFile` (Core) reads and writes it: INI
text like Godot's `ConfigFile` (numbers and booleans bare, strings in quotes), keeping sections it doesn't know. Every writer re-reads the
file and changes only its own section (`UserSettingsStore.Update`), so audio, display and keys can't wipe each other. A bad or missing
value falls back to its default; a bad `[input]` section as a whole falls back to the default keys.

`GameSettings` is an autoload (`project.godot`): at start-up, before the first scene, it loads display and keys, sets the window mode and
vsync on the `DisplayServer` and writes the key bindings into the `InputMap` (replacing each action's key events; mouse events stay).
Volumes stay with the `AudioDirector`.

### Key rebinding

`KeyBindings` (Core) holds two key slots per action for these actions: move up/down/left/right, attack, interact, inventory, crafting,
journal, track quest, rest, settings (O), quick save, quick load, restart. The mouse (the `pointer_primary` action) isn't rebindable.

- Click a key button, press the new key. **Esc cancels; Delete or Backspace clears the second key.** The main key can't be cleared.
- A key already used elsewhere **swaps**: the other action takes this slot's old key (the screen says so). If that would leave an action
  with no main key, it is refused instead ("give that action another key first").
- **Reserved, can't be bound:** Esc (pause, back), Enter (confirm), Delete and Backspace (clear), N (the debug overlay), and the modifier
  keys (Shift, Ctrl, Alt, Meta; Shift+click is a control).
- The defaults are the ones in `project.godot` (a test checks them slot for slot); the HUD's controls line and messages such as "H to rest" and
  "Game saved (F9 to load)" read the live bindings. Fixed text elsewhere (docs, the dialogue hint "Esc: close") still names the default keys.
- In a conversation, 1-9 and E/Enter/arrows are the box's own whatever the bindings say.

## Credits screen

`CreditsScreen` is built from `resources/credits/credits.tres` (`CreditsData` -> `CreditSectionData` -> `CreditLineData`: text, optional link,
optional note). A line with a link is a clickable `LinkButton` (opens the browser). Content: **"Art by Gridwright"** linking
https://gridwrightstudio.itch.io (required for the Harbor pack) and the four pack links, **"Sound effects by Kenney (kenney.nl)"** with the
four Kenney packs, **"Music by RandomMind (opengameart.org)"** with the three tracks.

**How it stays in sync with `CREDITS.md`:** the data is the credits screen's single source (edit the `.tres`, not code), and
`ShellWiringTests` compares it with `CREDITS.md`: every link in the Gridwright and Sound-and-music tables must be on the screen, every link
on the screen must appear in `CREDITS.md`, and the required Gridwright line must exist. `tools/check_scenes.py` also checks the file's
shape and that line. Adding an asset means: add it to `CREDITS.md`, then to `credits.tres` (the test tells you which link is missing).

## Debug overlay (plan "Debug overlay")

The **N overlay** (`PathProbe`) is a navigation debug tool, not a general debug overlay. It draws the nav-mesh outline (cyan) and, after a
left click sets point B, the path from the player to B (yellow; a red dashed line shows the straight line for contrast). It shows no text
or numbers: nothing about FPS, the player's position or cell, health or hunger, the current area, enemy counts or states, hitboxes, the
pause reasons or the tree's pause state. So it satisfies only the "see the nav mesh and paths" part of the plan item; the plan item stays open.
A fuller overlay (a toggle such as F3 with FPS, area, player cell and position, health/hunger, enemy count and state, the pause
reasons, and switches for hitboxes and the nav drawing) is a separate piece of work.

## Not done yet / limits

- One save slot. New game confirms because a later save replaces the old one.
- Gamepad navigation of the menus and gamepad rebinding (backlog: controller support); the menus work with mouse and keyboard focus.
- No menu music, no menu art or logo (the title "Iso ARPG" with "working title" is placeholder text, not a game name).
- Window mode and vsync are applied through the `DisplayServer`; no resolution or UI scale option. Borderless is a borderless window at its
  current size, not a maximised one.
- The settings screen doesn't ask before discarding anything (there is nothing to discard: changes apply and save at once).
- Death and respawn rules, the enemy hover highlight and export builds are separate backlog items.
