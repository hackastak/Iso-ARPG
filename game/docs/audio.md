# Sound and music (GD-17)

Everything is data: sound **cues** (`SfxData`) in one library, **tracks** (`MusicData`) on areas, and a small
`AudioDirector` autoload that plays them. The logic that doesn't need the engine (picking a stream, cooldowns, voice
limits, crossfades, volume maths, footsteps, the settings file) is in `src/Core/Audio/` with tests in
`tests/Game.Core.Tests/AudioTests.cs` and `ShippedAudioTests.cs`. Setting-agnostic: nothing in the code or the cue ids
is medieval, pirate or post-apocalyptic; re-theme by swapping the streams in the data.

## Buses

`default_bus_layout.tres`:

| Bus | Sends to | What plays there | Player slider |
| --- | --- | --- | --- |
| Master | (output) | everything | Master |
| Music | Master | area music | Music |
| SFX | Master | world sounds (swings, hits, footsteps, doors...) | Sound effects |
| UI | SFX | menu, journal, toast and quest sounds | (follows Sound effects) |

If the layout file is missing a bus, `AudioDirector` creates it at start-up (`AudioBuses.Required`).

## Playing sounds (code)

```csharp
AudioDirector.Play(CueIds.QuestStart);                          // UI / flat; a positional cue plays at the player
AudioDirector.PlayAt(CueIds.HitEnemy, enemy.GlobalPosition);    // from a spot in the world
AudioDirector.Footstep(player.GlobalPosition, onDeck: false);   // picks the area's or the deck's footstep cue
```

All three do nothing when there is no director or the library lacks the cue, so a missing sound never crashes. Cue ids
are constants in `src/Core/Audio/CueIds.cs`; a test and `tools/check_scenes.py` fail if the library lacks one.

Positional cues go through pooled `AudioStreamPlayer2D` voices (32 at once), panned and quieter with distance
(`MaxDistance`, in pixels). Cues with `Positional = false` use plain `AudioStreamPlayer` voices (12 at once).

## Adding a cue

1. Put the `.ogg` files under `game/audio/sfx/<pack>/` (keep the pack's `LICENSE.txt` beside them) and add the pack to
   `CREDITS.md` (name, author, license, price, attribution, link, folder). `check_scenes.py` and a test fail if an
   audio folder isn't named in `CREDITS.md` as `game/audio/<folder>/`.
2. Add a `SfxData` to `resources/audio/audio_library.tres` (editor: open it, add an element to `Cues`, add streams), or
   add an entry to `CUES` in `tools/gen_audio_resources.py` and re-run it (it copies the files out of the zips, writes
   the `.import` files and rewrites the library).
3. If code should play it, add a constant to `CueIds` (and to `CueIds.All`) and call `AudioDirector.Play`/`PlayAt`.

`SfxData` fields:

- `Id`: the stable name code uses.
- `Streams`: one or more variants. One is picked at random per play and never the same twice in a row.
- `VolumeDb`, `VolumeVarianceDb` (random ± per play), `PitchMin`/`PitchMax` (random per play).
- `Cooldown`: seconds between plays (stops machine-gun repeats). `MaxVoices`: copies sounding at once (0 = unlimited).
- `Bus`: `Sfx` or `Ui` (both obey the Sound effects slider).
- `Positional` / `MaxDistance`: heard from a point in the world, or flat.

The shipped cue volumes were set from measured loudness (ffmpeg `volumedetect` mean volume of each file) so the cues sit
together: hits about -18 dB mean, swings about -24, footsteps about -30 to -33, UI and jingles about -22. Adjust `VolumeDb`
by ear; the generator script's table is the source of the numbers.

## Music

`AreaData.Music` (a `MusicData`: `Id`, `Stream`, `VolumeDb`, `FadeSeconds`, `Loop`). When an `EnteredArea` event arrives
(walking across a join, a door, a boat trip, a load, a new game) the director crossfades to the area's track over
`FadeSeconds` (equal-power curve). Areas with the same track `Id` share one continuous track (the Village and East
Meadow music doesn't restart when you cross between them). An area with no `Music` keeps whatever is playing. A boat trip
crosses the area change behind the black card, so the music crossfades during the trip.

Current assignment:

| Area | Track | Source |
| --- | --- | --- |
| Village, East Meadow | `village_old_tower_inn` | RandomMind, "Medieval: The Old Tower Inn" (CC0) |
| Harbor | `harbor_rejoicing` | RandomMind, "Medieval: Rejoicing" (CC0) |
| Cottage, Stone house, Log cabin | `interior_muffled` | the Old Tower Inn loop, low-passed and quieter |
| Combat (every area, via the library default) | `combat_medieval_battle` | RandomMind, "Medieval: Battle" (CC0) |

To add a track: put the OGG in `game/audio/music/` (loop=true in its `.import`; the director also sets `Loop` on OGG
streams when `MusicData.Loop` is on), add a `MusicData` in `resources/audio/music/`, credit it, and set it on the
`AreaData`. To change what an area plays, change its `Music`.

### Combat music (GD-19)

While any enemy is after the player, the director crossfades from the area's track to a combat track, and back again
afterwards.

- **Aggroed** means the enemy's state machine is in `Chase`, `Attack` or `Hurt` (`CombatMusicState.IsAggroed`; Idle and
  Dead don't count). The director counts them every 0.2 s (real time, not scaled by hit-stop) over the `enemies` group.
- **Starting:** combat begins once there has been at least one aggroed enemy continuously for `CombatEnterDelay` seconds
  (default 0.3, so an enemy that notices you for an instant doesn't flip the music). The fade into the combat track is
  that track's own `FadeSeconds` (1.2 s for the shipped one).
- **Ending:** combat ends after `CombatHoldSeconds` (default 5, in the 4-6 s range asked for) with no aggroed enemy. Any
  enemy aggroing again in that time restarts the wait. Enemies lose sight of you after about 4 s before giving up the chase
  (`LoseSightTime`), so the music usually lasts about 9 s after you break away. The fade back is the area track's
  `FadeSeconds` (2.5 s).
- **Resuming:** when combat starts, the area track's playback position is remembered; when the music returns to that same
  track it starts from there (the track the crossfade may still have playing is simply faded back in). If you moved to a
  different track in the meantime (a door into an interior), it starts from the beginning.
- **Area changes:** walking across a seamless join with enemies still on you keeps the combat music (it switches to the
  new area's combat track if that is a different one, else it carries on). A door, boat trip, load or restart that leaves
  the enemies behind ends combat at once (no 5 s wait), because the freed enemies no longer count.
- **Data:** `AudioLibraryData.DefaultCombatMusic` (a `MusicData`) is the combat track for every area, with
  `CombatHoldSeconds` and `CombatEnterDelay` beside it; `AreaData.CombatMusic` overrides it for one area. No track at
  all means no combat music (the timing still runs). Shipped: `combat_medieval_battle` (RandomMind, "Medieval: Battle",
  CC0) as the library default, `VolumeDb` -6 (its mean level is about -15.7 dB, against -19.8 for the Village track and
  -14.7 for the Harbor track at -3 and -9 dB).
- The timing is Core (`src/Core/Audio/CombatMusicState.cs`, tests in `CombatMusicTests.cs`); the director only counts
  enemies and applies the result (`AudioDirector.InCombat` tells whether it is on).

### Where the music came from

The loops were downloaded as WAV from the OpenGameArt pages in `CREDITS.md` and converted with ffmpeg (not part of the
repo; `tools/gen_audio_resources.py` copies the results from `~/Developer/GODOT/assets/audio-gd17/`):

```
ffmpeg -i Loop_The_Old_Tower_Inn.wav -c:a libvorbis -q:a 4 village_old_tower_inn.ogg
ffmpeg -i Loop_Rejoicing.wav         -c:a libvorbis -q:a 4 harbor_rejoicing.ogg
ffmpeg -i Loop_The_Old_Tower_Inn.wav -af "lowpass=f=1100,volume=-6dB" -c:a libvorbis -q:a 3 interior_old_tower_inn_muffled.ogg
ffmpeg -i battle_1.wav -t 70.0 -af "afade=t=out:st=69.8:d=0.2" -c:a libvorbis -q:a 4 combat_medieval_battle.ogg   # GD-19
```

"Medieval: Battle" is a single 1 min 19 s file with no loop version: its music runs for the first 70 s, then a 9 s
silent tail. The OGG keeps those 70 s (the last 0.2 s faded so the restart doesn't click) and loops by starting over, which
is not seamless: there is a short gap where the ending chord stops and the intro starts. The sources (the WAV and MP3
from the page) are in `~/Developer/GODOT/assets/audio-gd19/`; `tools/gen_audio_resources.py` copies the OGG from there.

## Which event plays which cue

| Cue id | Played when | From |
| --- | --- | --- |
| `player_swing` | the player's swing becomes active | `Player.UpdateAttack` |
| `enemy_swing` | an enemy's swing becomes active | `Enemy` |
| `hit_enemy` | any enemy takes a hit | `Hurtbox.ReceiveHit` (enemy faction) |
| `player_hurt` | the player takes a hit; also the Starving warning and every starvation tick | `Hurtbox.ReceiveHit` (player faction), `HungerController` |
| `enemy_death` | an enemy dies | `Enemy.OnDied` |
| `footstep` / `footstep_interior` / `footstep_deck` | every stride while walking (outdoors / inside a building / on a dock deck) | `Player` (Core `FootstepTimer`, 54 px per step) |
| `item_pickup` | an item is taken | EventBus `ItemPickedUp` |
| `chest_open` | a chest opens | EventBus `ChestOpened` |
| `door_open` / `door_close` | start of a door fade / after arriving | `LevelBuilder` (doors only) |
| `travel_depart` / `travel_arrive` | a boat trip starts / as the card fades, before the fade in | `LevelBuilder`; ids from `TravelRouteData.DepartCue/ArriveCue` |
| `dialogue_open` | a conversation starts | EventBus `TalkedTo` |
| `dialogue_advance` | each next line or choice | `DialoguePanel` |
| `quest_start` / `quest_progress` / `quest_complete` | the quest toast shows (`quest_progress` is also the Hungry warning) | `QuestTracker` (`HungerController`) |
| `inventory_open` / `inventory_close` | I toggles the bag; C toggles the crafting window | `InventoryPanel`, `CraftingPanel` |
| `journal_open` / `journal_close` | J toggles the journal | `JournalPanel` |
| `craft_item` | a craft succeeds (Kenney `chop` and `metalLatch`, mean about -19 dB, set to -3 dB on the UI bus) | `CraftingPanel` |
| `ui_click` | a menu or the pause overlay opens/closes, an SFX slider is released, the tracked quest is cycled or picked | `SettingsScreen`, `QuestTracker` |

Footsteps: `AreaData.FootstepCue` picks the area's cue ("" = `footstep`; the three interiors use `footstep_interior`),
and a dock deck cell always uses `footstep_deck`. A route's `DepartCue`/`ArriveCue` can be empty for silence.

## Volume settings

The **Sound** tab of the settings screen (O in the game, or Settings in the main menu or the pause menu; see game-shell.md) has the
Master, Music and Sound effects sliders (0-100 %). It replaces the old standalone sound window (`AudioOptionsPanel`, removed).
Changes are heard at once and are saved when a slider is released or the screen closes. The values are linear amplitude (50 % is
about -6 dB, 0 % mutes the bus). They live in `user://settings.cfg`, section `[audio]`, keys `master`, `music`, `sfx` (defaults 0.8,
0.6, 0.8), in the same text format as Godot's `ConfigFile`. The same file holds the `[display]` and `[input]` sections (game-shell.md):
every writer re-reads the file and changes only its own section, so none wipes another's. The game save is not involved, so the save
format is not affected. On macOS the file is in `~/Library/Application Support/Godot/app_userdata/game/`.

The director keeps playing music and sounds while the world is paused (it is in the "always" process mode), so the pause menu and
conversations don't cut the music. Quitting to the main menu fades the music out (the director is an autoload, so it would otherwise play on).

## Notes and limits

- The director is an autoload (`project.godot`), so music carries on through R restarts. If an editor drops the autoload
  line, `LevelBuilder` adds a director to itself (with a warning) and the music restarts with the scene.
- Hit-stop (`Engine.TimeScale`) does not slow sounds or crossfades (the director uses real time).
- Combat music doesn't duck for dialogue or the pause menu (the world is paused then, so enemies stop, but the track keeps playing; combat ends after its usual timeout).
- No voice, ambience loops (wind, water) or per-material footsteps beyond grass/wood yet. There is no menu music: the main menu is silent.
- The Kenney packs have no sword-swing "whoosh"; `player_swing` uses the knife slices.
