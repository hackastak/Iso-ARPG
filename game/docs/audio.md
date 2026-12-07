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

To add a track: put the OGG in `game/audio/music/` (loop=true in its `.import`; the director also sets `Loop` on OGG
streams when `MusicData.Loop` is on), add a `MusicData` in `resources/audio/music/`, credit it, and set it on the
`AreaData`. To change what an area plays, change its `Music`.

### Where the music came from

The loops were downloaded as WAV from the OpenGameArt pages in `CREDITS.md` and converted with ffmpeg (not part of the
repo; `tools/gen_audio_resources.py` copies the results from `~/Developer/GODOT/assets/audio-gd17/`):

```
ffmpeg -i Loop_The_Old_Tower_Inn.wav -c:a libvorbis -q:a 4 village_old_tower_inn.ogg
ffmpeg -i Loop_Rejoicing.wav         -c:a libvorbis -q:a 4 harbor_rejoicing.ogg
ffmpeg -i Loop_The_Old_Tower_Inn.wav -af "lowpass=f=1100,volume=-6dB" -c:a libvorbis -q:a 3 interior_old_tower_inn_muffled.ogg
```

## Which event plays which cue

| Cue id | Played when | From |
| --- | --- | --- |
| `player_swing` | the player's swing becomes active | `Player.UpdateAttack` |
| `enemy_swing` | an enemy's swing becomes active | `Enemy` |
| `hit_enemy` | any enemy takes a hit | `Hurtbox.ReceiveHit` (enemy faction) |
| `player_hurt` | the player takes a hit | `Hurtbox.ReceiveHit` (player faction) |
| `enemy_death` | an enemy dies | `Enemy.OnDied` |
| `footstep` / `footstep_interior` / `footstep_deck` | every stride while walking (outdoors / inside a building / on a dock deck) | `Player` (Core `FootstepTimer`, 54 px per step) |
| `item_pickup` | an item is taken | EventBus `ItemPickedUp` |
| `chest_open` | a chest opens | EventBus `ChestOpened` |
| `door_open` / `door_close` | start of a door fade / after arriving | `LevelBuilder` (doors only) |
| `travel_depart` / `travel_arrive` | a boat trip starts / as the card fades, before the fade in | `LevelBuilder`; ids from `TravelRouteData.DepartCue/ArriveCue` |
| `dialogue_open` | a conversation starts | EventBus `TalkedTo` |
| `dialogue_advance` | each next line or choice | `DialoguePanel` |
| `quest_start` / `quest_progress` / `quest_complete` | the quest toast shows | `QuestTracker` |
| `inventory_open` / `inventory_close` | I toggles the bag | `InventoryPanel` |
| `journal_open` / `journal_close` | J toggles the journal | `JournalPanel` |
| `ui_click` | the sound window opens/closes, an SFX slider is released | `AudioOptionsPanel` |

Footsteps: `AreaData.FootstepCue` picks the area's cue ("" = `footstep`; the three interiors use `footstep_interior`),
and a dock deck cell always uses `footstep_deck`. A route's `DepartCue`/`ArriveCue` can be empty for silence.

## Volume settings

Press **O** for the sound window: Master, Music and Sound effects sliders (0-100 %). Changes are heard at once and are
saved when a slider is released or the window closes (O or Esc). The values are linear amplitude (50 % is about -6 dB, 0 %
mutes the bus). They live in `user://settings.cfg`, section `[audio]`, keys `master`, `music`, `sfx` (defaults 0.8, 0.6,
0.8), in the same text format as Godot's `ConfigFile`; other sections in the file are kept. The game save is not
involved, so the save version stays at 5. On macOS the file is in `~/Library/Application Support/Godot/app_userdata/game/`.

## Notes and limits

- The director is an autoload (`project.godot`), so music carries on through R restarts. If an editor drops the autoload
  line, `LevelBuilder` adds a director to itself (with a warning) and the music restarts with the scene.
- Hit-stop (`Engine.TimeScale`) does not slow sounds or crossfades (the director uses real time).
- No voice, ambience loops (wind, water) or per-material footsteps beyond grass/wood yet; no pause menu exists, so the
  sound window is the only options UI.
- The Kenney packs have no sword-swing "whoosh"; `player_swing` uses the knife slices.
