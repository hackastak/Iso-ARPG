# Dialogue and NPCs

Conversations as data (`DialogueData`), non-hostile NPCs you talk to with E (`NpcData`), a conversation box, and the
dialogue flags that persist in the save (v4). Setting-agnostic: nothing in the code knows any story; the only content
is one placeholder **test** NPC (below). Builds on the quest backbone (`quests-and-events.md`): talking publishes
`TalkedTo`, so `TalkTo` quest objectives work, and dialogue conditions and actions read and change quests.

## Dialogue data

Resources in `game/resources/dialogue/` (`src/Data/`); the logic is in Core (`src/Core/Dialogue/`, xUnit-tested).

- `DialogueData`: `Id`, `Nodes`, `IsTestData`.
- `DialogueNodeData`: `Id` (unique in the dialogue), `Speaker` (empty = the NPC's name), `Text`, `Entry`, `Conditions`,
  `Actions`, `Choices`.
- `DialogueChoiceData`: `Text`, `Next` (a node id; empty ends the conversation), `Conditions`, `Actions`.
- `DialogueConditionData` (`Kind`, `Target`, `Count`) and `DialogueActionData` (`Kind`, `Target`, `Count`):

| Condition kind | Target | Passes when |
| -------------- | ------ | ----------- |
| `QuestNotStarted` / `QuestActive` / `QuestComplete` | quest id | the quest log says so |
| `HasItem` | item id | the bag holds at least `Count` |
| `FlagSet` / `FlagNotSet` | flag name | the flag is / isn't set |

| Action kind | Target | Does |
| ----------- | ------ | ---- |
| `StartQuest` | quest id | starts the quest (the usual "New quest" toast); nothing if it already started |
| `GiveItem` | item id | adds `Count` to the bag; what doesn't fit lands at the player's feet |
| `TakeItem` | item id | removes up to `Count` from the bag |
| `SetFlag` / `ClearFlag` | flag name | sets or clears a named flag (letters, digits, underscores) |

How a conversation walks (`DialogueSession`):

- It begins at the first **Entry** node (in list order) whose conditions pass. Several entries are how an NPC greets you
  differently depending on quest state or flags; the last entry must have no conditions so a conversation always starts.
- Showing a node runs its **actions**. Picking a choice runs the choice's actions, then moves to `Next` (running that
  node's actions) or ends.
- A choice is **visible** when its conditions pass and, if it has a `Next`, the target node's own conditions pass too.
  Hidden choices aren't listed.
- A node's choices are either all **text choices** (listed, picked with the mouse, number keys or arrows + E) or all
  **continue links** (empty `Text`; E/click advances and takes the first visible one). A node with no choices ends the
  conversation when advanced. At most 9 choices per node (the number keys).
- Cycles are fine (a hub node you return to); every step needs input.

Validation (`DialogueValidation`, used by the tests, by `tools/check_scenes.py`, and logged by the game at start): missing or
duplicate ids, empty text, dangling `Next`, no Entry or a conditional last Entry, unreachable nodes, mixed
text/continue choices, more than 9 choices, unknown quest or item ids in conditions and actions, bad counts and flag names.

## NPCs

- `NpcData` (`resources/npcs/`): `Id` (stable; what `TalkedTo` and `TalkTo` objectives use), `DisplayName`, `Sprite` (a
  `CharacterSpriteData`, reuse an existing Gridwright character such as `resources/characters/knight.tres`), `Tint` (colour
  multiplier so copies of a sprite look different), `Dialogue`, `TalkRange` (ground px, default 56), `IsTestData`.
- **Placing:** an area lists them in `AreaData.Npcs` (`NpcPlacementData`: the `Npc`, the map cell `CellX`/`CellY`, and a
  `Facing` 0 E ... 7 NE). The cell must be plain floor in that area's map (not a wall, prop, marker, spawn, water or void) and
  two NPCs can't share one; both are checked. `LevelBuilder` spawns them when the area loads (`NpcScene` =
  `scenes/npcs/Npc.tscn`); they have no run state, so they are always there.
- The `Npc` node is a static body on the world layer (blocks the player and enemies like a prop; it can't be hit), a direct
  child of the y-sorted level with its origin at the feet, drawn idle with a `CharacterSprite`. It shows its name over its head
  and "[E] Talk to <name>" when E would talk to it, and turns to face you while you talk.
- **Who gets E** (`InteractPriority`, Core, decided by the `InteractDirector`): an item in reach first (E takes it), then the door or travel stop you are standing on, then the nearest talkable NPC or closed chest. Every handler yields to the ones above it, so it doesn't depend on node order. See `chests.md`.
- Talking publishes `TalkedTo(npcId)` first, then picks the entry node, so a `TalkTo` objective that completes on this
  talk is already visible to the greeting.

## The conversation box

A box along the bottom (`DialoguePanel`): speaker, the line, the visible choices, a hint.

- **E / Enter / click**: continue a plain line, or pick the highlighted choice. **1-9 / click**: pick a choice. **Up/Down (or
  W/S)** move the highlight; the mouse hover highlights too. **Esc** closes the conversation.
- While it is open the box handles input first, so E doesn't also pick things up and I/J/C/O/H don't open panels or rest (`ConversationInput`, camp.md; the F6/F7 hunger debug keys and the N overlay are ignored too) (F5 and F9 still
  reach the game: F5 is refused, F9 loads).
- **Behaviour while talking:** the player can't move or attack (`Player.InputLocked`) and **the world is paused**
  (`GamePause`, reason `Conversation`; see game-shell.md): enemies, hunger, camp timers and animations stand still, and only the
  box (process mode "always"), the audio and F9 keep running. The pause ends with the conversation, also if the level is unloaded.
  **Saving is refused** during a conversation ("Can't save during a conversation"), like during a door or boat trip. F9 loads
  normally (the scene reloads and the conversation is gone). Esc closes the conversation; it does not also open the pause menu.

## Flags and the save (v4)

`GameFlags` (Core) holds the named flags; the `DialogueController` node owns them. They reset on R (a fresh run) and are
saved as `flags` (sorted names) in **save v4**; loading restores them (before the world is rebuilt, like quests). A v3 (or
older) save migrates to v4 with no flags set; quest state and everything else carries over.

## The test NPC (TEST DATA)

"Test Dockhand" (`resources/npcs/test_dockhand.tres`, id `test_dockhand`) stands on the Harbor pier next to the shore end
(cell 11,3, facing the shore; the boat stop cells stay free and out of talk range). It uses the knight sprite with a blue tint.
Its dialogue (`resources/dialogue/test_dockhand_dialogue.tres`) and a tiny quest (`resources/quests/test_talk_to_dockhand.tres`,
in the placeholder `test_chapter`) are marked `IsTestData` and contain only neutral "(Test)" lines; delete all of them when
real content exists.

- The greeting **branches on the existing test quest** `test_clear_harbor_bandits`: complete, active, or (otherwise)
  "not started" text. Then a menu:
  - "Start the test errand.": a `StartQuest` action for `test_talk_to_dockhand` (only while it hasn't started).
  - "Ask for a test item.": `GiveItem` 1 bread and `SetFlag test_dockhand_gift` (the choice disappears once the flag is
    set, also after a save and load).
  - "Hand back a bread.": only while the bag has bread; `TakeItem` 1 bread.
  - "Goodbye."
- **TalkTo proof:** start the errand, close the conversation, talk to the Dockhand again: `TalkedTo` completes the objective
  and the "Quest complete: Talk to the Test Dockhand" toast appears (no reward).

## Adding an NPC

1. Write a `DialogueData` (Inspector: New Resource -> DialogueData) in `resources/dialogue/`; mark an Entry node; keep the
   last Entry unconditional.
2. Create an `NpcData` in `resources/npcs/` (id, name, sprite, dialogue).
3. In the area's `AreaData`, add an `NpcPlacementData` to `Npcs` with a floor cell.
4. For a `TalkTo` objective, use the NPC's id as the target.
5. Run `python3 tools/check_scenes.py` and the tests.

## Limitations (not done yet)

- No portraits, typewriter text, voices, or per-NPC schedules; NPCs stand still. No shops or turn-in UI.
- Enemies aren't told about NPCs for navigation: they path through an NPC's cell and push against its body (it blocks them).
- `Count` on conditions and actions only matters for items; quest rewards still are items only (no XP or gold).
- Dialogue text isn't localised; there is no variable substitution (player name and so on).
