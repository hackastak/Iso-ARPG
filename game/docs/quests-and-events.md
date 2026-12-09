# Quests and the event bus

The quest backbone: an engine-free event bus, quests and chapters as data, a journal (J) with HUD toasts, and quest
state in the save (v3). It is setting-agnostic: quests name ids (enemy types, areas, items, NPCs) and carry their own
text; nothing in the code knows about a story. There is one placeholder **test** quest (below) until real content
exists.

## Event bus

`Game.Core.Events.EventBus` (Core, no Godot) is a typed publish/subscribe hub. `Subscribe<T>(handler)` returns an
`IDisposable`; a handler for a base type (e.g. `GameEvent`) gets every event. `Publish` runs over a snapshot, so a
handler may publish or unsubscribe while it runs.

Events (`GameEvent` records, `src/Core/Events/EventBus.cs`):

| Event | Published by | Data |
| ----- | ------------ | ---- |
| `EnemyKilled` | `Enemy.OnDied` | enemy type id (`EnemyData.Id`, falls back to the file name) and the area id it spawned in |
| `ItemPickedUp` | `PlayerInventory.TryPickupNearest` | item id and how many went into the bag |
| `EnteredArea` | `LevelBuilder` (area changes: new game, load, doors, seamless border, boat) | area id |
| `TalkedTo` | `DialogueController` (when E starts a conversation with an NPC; see `dialogue.md`) | NPC id |
| `ChestOpened` | `Chest` (when a chest is opened; see `chests.md`) | chest id and area id |
| `ItemCrafted` | `CraftingPanel` (after a successful craft; see `crafting.md`) | recipe id, output item id and total count |
| `HungerLevelChanged` | `HungerController` (see `hunger.md`) | previous and new hunger level |
| `CampPlaced` | `CampController` (a camp was set up; see `camp.md`) | area id |
| `RestedAtCamp` | `CampController` (H at a camp, which also saves; see `camp.md`) | area id and the health restored |

The game's bus is `GameEvents.Bus` (`src/Nodes/GameEvents.cs`), a static that outlives scene reloads (F9, R), so a
node that subscribes must dispose its subscription in `_ExitTree`. Area-change and kill events also stay available
as the old C# events (`LevelBuilder.AreaEntered`, `Enemy.Defeated`); the bus is for systems that shouldn't know about
those nodes.

## Quest data

Resources in `game/resources/quests/` (`src/Data/`):

- `QuestData`: `Id`, `Title`, `Description`, `Objectives` (`QuestObjectiveData`), `Rewards` (`QuestRewardData`),
  **Start** group (`AutoStart`: None / NewGame / EnterArea, and `StartArea`), and `IsTestData`.
- `QuestObjectiveData`: `Kind` and `Target`, `Count`, optional `Area` filter, optional `Text` (else a generated line):
  - `KillCount`: `Target` an enemy type id, `Count` kills; `Area` limits it to kills in that area.
  - `ReachArea`: `Target` an area id (count is always 1).
  - `CollectItem`: `Target` an item id, `Count` items picked up **after the quest starts** (not what's already in the
    bag); `Area` optional.
  - `TalkTo`: `Target` an NPC id (`NpcData.Id`); counts each conversation started with that NPC after the quest starts.
  - Optional **Marker target** fields (`TargetArea`, `TargetObject`, `TargetMarker`, `TargetCell`) say where the
    objective marker points; the defaults are in `objective-tracking.md`.
- `QuestRewardData`: an `ItemData` and a count. Rewards are items only (there is no XP or gold yet).
- `ChapterData`: `Id`, `Title`, `Quests`, and `Requirements`, which is **reserved and unused** (gating isn't designed).
- `QuestBookData` (`quest_book.tres`): every quest and chapter. The `QuestTracker` node in `TestLevel.tscn` loads it.

Rules (`QuestLog`, Core, xUnit-tested):

- Quests start by `AutoStart` (NewGame: on a new game/R restart; EnterArea: the first time the player enters
  `StartArea`) or from code (`QuestTracker.StartQuest(id)`). Only events after a quest starts count.
- Objectives count in parallel, in any order; progress stops at the count. When all are done the quest completes
  once and its rewards are granted once (into the bag; what doesn't fit is dropped at the player's feet).
- On `EnteredArea`, auto-starts happen first, then counting (a quest can start and reach its area in one step).

Checks: `QuestValidation` (run by the tracker at start, errors logged with `GD.PushError`, and by the tests) and
`tools/check_scenes.py` validate ids, titles, objectives, targets (enemy type, area, item, NPC ids), area filters,
the start rule, rewards against `item_database.tres`, that every quest is in the book, and that a quest is in at
most one chapter.

## Journal and toasts

- **J** toggles the journal (right side; Esc closes): active quests with description, objective lines (n/N, green
  when done) and rewards, then completed quests. Test quests show "(test)".
- Each active quest has a **Track** button, and **T** cycles the tracked quest: its objective gets a world marker, a
  compass arrow and a HUD line (see `objective-tracking.md`).
- Toasts (top right, a few seconds): "New quest: …", "<quest title>: <objective> n/N", "Quest complete: …", "Reward: …".

## Saves (v3)

`SaveGameData.quests`: the started quests (`id`, `status` active/completed, `progress` per objective). On F9 the
quests are restored before the world is rebuilt (so entering the saved area doesn't re-start or re-toast anything);
completed quests are never rewarded again. Loading is forgiving: unknown quests and bad statuses are skipped and
progress is padded/clamped to the current data; an active quest whose objectives are all done is marked completed
without rewards.

Save **v9** (camp.md) adds the camps the player set up. Save **v8** (hunger.md) adds the hunger meter. Save **v7** (loot.md) adds item rarity and affix rolls. Save **v6** adds `trackedQuest` (the quest the marker follows; empty in older saves, where the first active quest is
tracked). A **v2** (or v1) save migrates to v3 with no quests started. Quests that start on entering an area then start the
next time the player enters it (including when the loaded save is already in that area).

## The test quest (TEST DATA)

`resources/quests/test_clear_harbor_bandits.tres`, "Clear the Harbor bandits", is **placeholder test data**
(`IsTestData = true`, its description says so) to exercise the backbone; it is in the placeholder chapter
`test_chapter.tres`. Replace or delete both when real quests exist.

- Starts on the **first entry into the Harbor** (`AutoStart = EnterArea`, `StartArea = "harbor"`). Chosen over "on
  new game" because it needs no new-game hook and also works for saves migrated from v2.
- Objective: defeat 3 `bandit` in the Harbor (Village bandits don't count). Reward: 2 Bread.
- Edge case: kills before the quest starts don't count, and defeated enemies don't respawn, so a v2 save made after
  the Harbor bandits were already dead can't finish it (start a new game, R after dying, to test it).

## Adding a quest

1. Create a `QuestData` in `resources/quests/` (Inspector: New Resource → QuestData), set the id, title,
   description, objectives and rewards, and how it starts.
2. Add it to `quest_book.tres` (and optionally to one chapter).
3. Enemy types need an `Id` on their `EnemyData` (`bandit.tres` has `Id = "bandit"`).
4. Run `python3 tools/check_scenes.py` and the tests.

Dialogue can start quests and test quest state: see `dialogue.md`. Not done yet: gating (chapter requirements), quest givers and turn-in, XP/gold
rewards, failure or timed quests (tracking a quest on screen is in: see `objective-tracking.md`).

## Test TalkTo quest (TEST DATA)

`resources/quests/test_talk_to_dockhand.tres` ("Talk to the Test Dockhand") has one `TalkTo` objective on the test NPC and
no auto-start: the Test Dockhand's dialogue starts it (`StartQuest`), and the next conversation completes it. Details in
`dialogue.md`.
