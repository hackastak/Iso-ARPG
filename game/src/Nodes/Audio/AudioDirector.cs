using System;
using System.Collections.Generic;
using Game.Core.Audio;
using Game.Core.Events;
using Game.Data;
using Game.Nodes.Enemies;
using Godot;

namespace Game.Nodes.Audio;

/// <summary>
/// The game's sound system, registered as an autoload (so music carries on across a scene reload). Plays sound cues
/// by id from the <see cref="AudioLibraryData"/> (positional in the world through pooled AudioStreamPlayer2D voices,
/// flat for the UI), limits voices and repeats per cue (Core <see cref="CueScheduler"/>), crossfades area music
/// (Core <see cref="MusicCrossfader"/>) when an <see cref="EnteredArea"/> event arrives, and plays pickup, chest and
/// dialogue cues from the EventBus. Volume settings (Master/Music/SFX) are applied to the buses and saved in
/// user://settings.cfg. Everything is a no-op when there is no director (tools, tests) or the library lacks a cue.
/// Gameplay code calls the static <see cref="Play"/> / <see cref="PlayAt"/>. See docs/audio.md.
/// </summary>
public partial class AudioDirector : Node
{
    public const string LibraryPath = "res://resources/audio/audio_library.tres";

    /// <summary>Voices that can sound at once in the world / flat; further requests are dropped.</summary>
    private const int MaxWorldVoices = 32;
    private const int MaxFlatVoices = 12;

    public static AudioDirector? Instance { get; private set; }

    public AudioSettings Settings { get; private set; } = AudioSettings.Default;

    /// <summary>Raised when a volume changes (the options panel refreshes).</summary>
    public event Action? SettingsChanged;

    /// <summary>The track id that is playing (or fading in), or null.</summary>
    public string? CurrentMusic => _fader.Current;

    /// <summary>True while the combat music is on (an enemy has been after the player; see <see cref="CombatMusicState"/>).</summary>
    public bool InCombat => _combat.InCombat;

    private readonly Dictionary<string, SfxData> _cues = new();
    private readonly Dictionary<string, CueDef> _defs = new();
    private readonly CueScheduler _scheduler = new();
    private readonly Random _rng = new();
    private readonly List<Voice> _voices = new();
    private readonly MusicCrossfader _fader = new();
    private readonly AudioStreamPlayer?[] _music = new AudioStreamPlayer?[2];
    private readonly MusicData?[] _musicData = new MusicData?[2];
    private int _currentSlot = -1;
    private int _previousSlot = -1;
    private WorldData? _world;
    private AudioLibraryData? _library;
    private readonly CombatMusicState _combat = new();
    private MusicData? _areaTrack;          // the current area's music (what plays outside combat)
    private MusicData? _areaCombatTrack;    // the current area's own combat track (null: the library default)
    private float _combatAccum;
    private string? _resumeId;              // the area track we left for combat, and where it was
    private float _resumePos;
    private string _areaFootstep = CueIds.Footstep;
    private ulong _lastTicks;
    private readonly List<IDisposable> _subscriptions = new();

    private sealed class Voice
    {
        public Node Player = null!;
        public bool Positional;
        public string? CueId;
    }

    // --- static front door (gameplay code uses these) -----------------------------------------------------------

    /// <summary>Plays a cue flat (UI) or, for a positional cue, from the player's position.</summary>
    public static void Play(string cueId) => Instance?.PlayCue(cueId, null);

    /// <summary>Plays a cue from a spot in the world (flat if the cue isn't positional).</summary>
    public static void PlayAt(string cueId, Vector2 worldPosition) => Instance?.PlayCue(cueId, worldPosition);

    /// <summary>Plays the cue for the player's footstep: the deck sound on a dock deck, else this area's.</summary>
    public static void Footstep(Vector2 worldPosition, bool onDeck)
    {
        if (Instance is not { } d) return;
        d.PlayCue(onDeck ? CueIds.FootstepDeck : d._areaFootstep, worldPosition);
    }

    /// <summary>Makes sure a director exists: normally the AudioDirector autoload in project.godot; if an editor overwrote
    /// the autoload list, the level adds one to itself (it then restarts with the scene).</summary>
    public static void EnsureExists(Node host)
    {
        if (Instance != null) return;
        GD.PushWarning("AudioDirector: not registered as an autoload in project.godot; adding it to the level instead.");
        host.AddChild(new AudioDirector { Name = "AudioDirector" });
    }

    /// <summary>Gives the director the world so it can find an area's music and footstep sound by id. Called by the level.</summary>
    public static void SetWorld(WorldData? world)
    {
        if (Instance != null) Instance._world = world;
    }

    // --- lifecycle ----------------------------------------------------------------------------------------------

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always; // sounds and fades keep going during hit-stop and pauses
        EnsureBuses();
    }

    public override void _ExitTree()
    {
        foreach (IDisposable s in _subscriptions) s.Dispose();
        _subscriptions.Clear();
        if (Instance == this) Instance = null;
    }

    public override void _Ready()
    {
        LoadLibrary();
        Settings = AudioSettingsStore.Load();
        ApplySettings();
        for (int i = 0; i < _music.Length; i++)
        {
            _music[i] = new AudioStreamPlayer { Name = "Music" + i, Bus = AudioBuses.Music, VolumeDb = VolumeMath.SilenceDb };
            AddChild(_music[i]);
        }
        _lastTicks = Time.GetTicksUsec();

        _subscriptions.Add(GameEvents.Bus.Subscribe<EnteredArea>(e => OnEnteredArea(e.AreaId)));
        _subscriptions.Add(GameEvents.Bus.Subscribe<ItemPickedUp>(_ => PlayCue(CueIds.ItemPickup, PlayerPosition())));
        _subscriptions.Add(GameEvents.Bus.Subscribe<ChestOpened>(_ => PlayCue(CueIds.ChestOpen, PlayerPosition())));
        _subscriptions.Add(GameEvents.Bus.Subscribe<TalkedTo>(_ => PlayCue(CueIds.DialogueOpen, null)));
    }

    public override void _Process(double delta)
    {
        // Real time, not scaled: a hit-stop (Engine.TimeScale ~0) must not freeze a crossfade.
        ulong now = Time.GetTicksUsec();
        float dt = Mathf.Min(0.25f, (now - _lastTicks) / 1_000_000f);
        _lastTicks = now;

        ReleaseFinishedVoices();
        TickMusic(dt);
        TickCombat(dt);
    }

    // --- cues ---------------------------------------------------------------------------------------------------

    private void LoadLibrary()
    {
        AudioLibraryData? lib = ResourceLoader.Exists(LibraryPath) ? GD.Load<AudioLibraryData>(LibraryPath) : null;
        if (lib == null)
        {
            GD.PushWarning($"AudioDirector: no sound library at {LibraryPath}; the game is silent.");
            return;
        }
        _library = lib;
        _combat.HoldSeconds = lib.CombatHoldSeconds;
        _combat.EnterDelay = lib.CombatEnterDelay;
        foreach (string problem in lib.Validate()) GD.PushError($"AudioDirector: sound library: {problem}");
        foreach ((string id, SfxData cue) in lib.ByCueId())
        {
            _cues[id] = cue;
            _defs[id] = cue.ToCore();
        }
    }

    private void PlayCue(string cueId, Vector2? position)
    {
        if (string.IsNullOrEmpty(cueId) || !_cues.TryGetValue(cueId, out SfxData? data) || !_defs.TryGetValue(cueId, out CueDef? def)) return;
        CuePlay? request = _scheduler.Request(def, Time.GetTicksMsec() / 1000.0, _rng);
        if (request is not { } play) return;
        if (play.StreamIndex >= data.Streams.Count || data.Streams[play.StreamIndex] is not { } stream)
        {
            _scheduler.Release(cueId);
            return;
        }

        string bus = def.Bus == CueBus.Ui ? AudioBuses.Ui : AudioBuses.Sfx;
        Vector2? at = def.Positional ? position ?? PlayerPosition() : null;
        Voice? voice = at != null ? FreeVoice(positional: true) : FreeVoice(positional: false);
        if (voice == null)
        {
            _scheduler.Release(cueId);
            return;
        }
        voice.CueId = cueId;
        if (voice.Player is AudioStreamPlayer2D p2)
        {
            p2.GlobalPosition = at!.Value;
            p2.MaxDistance = def.MaxDistance;
            p2.Bus = bus;
            p2.Stream = stream;
            p2.VolumeDb = play.VolumeDb;
            p2.PitchScale = play.PitchScale;
            p2.Play();
        }
        else if (voice.Player is AudioStreamPlayer p)
        {
            p.Bus = bus;
            p.Stream = stream;
            p.VolumeDb = play.VolumeDb;
            p.PitchScale = play.PitchScale;
            p.Play();
        }
    }

    private Voice? FreeVoice(bool positional)
    {
        int count = 0;
        foreach (Voice v in _voices)
        {
            if (v.Positional != positional) continue;
            count++;
            if (v.CueId == null) return v;
        }
        if (count >= (positional ? MaxWorldVoices : MaxFlatVoices)) return null;
        Node player = positional
            ? new AudioStreamPlayer2D { Attenuation = 1.2f, Bus = AudioBuses.Sfx }
            : new AudioStreamPlayer { Bus = AudioBuses.Sfx };
        AddChild(player);
        var voice = new Voice { Player = player, Positional = positional };
        _voices.Add(voice);
        return voice;
    }

    private void ReleaseFinishedVoices()
    {
        foreach (Voice v in _voices)
        {
            if (v.CueId == null) continue;
            bool playing = v.Player is AudioStreamPlayer2D p2 ? p2.Playing : v.Player is AudioStreamPlayer p && p.Playing;
            if (playing) continue;
            _scheduler.Release(v.CueId);
            v.CueId = null;
        }
    }

    private Vector2? PlayerPosition()
        => GetTree()?.GetFirstNodeInGroup("player") is Node2D p && GodotObject.IsInstanceValid(p) ? p.GlobalPosition : null;

    // --- music --------------------------------------------------------------------------------------------------

    private void OnEnteredArea(string areaId)
    {
        AreaData? area = _world?.Find(areaId);
        if (area == null) return;
        _areaFootstep = string.IsNullOrEmpty(area.FootstepCue) ? CueIds.Footstep : area.FootstepCue;
        if (area.Music is { Stream: not null } track) _areaTrack = track;
        _areaCombatTrack = area.CombatMusic;
        _combat.AreaChanged(CountAggroed()); // a swap that left the enemies behind ends combat at once; a chase across a join goes on
        ApplyMusic();
    }

    // --- combat music ---------------------------------------------------------------------------------------------

    /// <summary>The track that plays in combat here: the area's own, else the library's default, else none.</summary>
    private MusicData? CombatTrack()
        => _areaCombatTrack is { Stream: not null } own ? own
         : _library?.DefaultCombatMusic is { Stream: not null } shared ? shared : null;

    /// <summary>Plays what should be playing now: the combat track in combat (if there is one), else the area's track.</summary>
    private void ApplyMusic()
    {
        MusicData? combat = _combat.InCombat ? CombatTrack() : null;
        MusicData? want = combat ?? _areaTrack;
        if (want == null) return;
        string wantId = TrackId(want);
        if (wantId == _fader.Current) return;
        float from = 0f;
        if (combat != null)
        {
            // Leaving the area's track for combat: remember where it was, to pick up there afterwards.
            if (_areaTrack != null && _fader.Current == TrackId(_areaTrack) && _currentSlot >= 0 && _music[_currentSlot] is { } playing)
            {
                _resumeId = _fader.Current;
                _resumePos = playing.GetPlaybackPosition();
            }
        }
        else
        {
            if (_resumeId == wantId) from = _resumePos;
            _resumeId = null;
        }
        PlayMusic(want, from);
    }

    private void TickCombat(float dt)
    {
        _combatAccum += dt;
        if (_combatAccum < 0.2f) return; // a few polls a second is plenty for music
        float elapsed = _combatAccum;
        _combatAccum = 0f;
        if (_combat.Tick(elapsed, CountAggroed()) != CombatChange.None) ApplyMusic();
    }

    /// <summary>How many enemies are after the player right now (chasing, attacking or flinching).</summary>
    private int CountAggroed()
    {
        if (!IsInsideTree()) return 0;
        int n = 0;
        foreach (Node node in GetTree().GetNodesInGroup(Enemy.Group))
            if (node is Enemy e && IsInstanceValid(e) && e.IsInsideTree() && !e.IsQueuedForDeletion() && CombatMusicState.IsAggroed(e.State)) n++;
        return n;
    }

    private static string TrackId(MusicData track) => string.IsNullOrEmpty(track.Id) ? track.ResourcePath : track.Id;

    /// <summary>Crossfades to a track (nothing happens if it is already the current one).</summary>
    public void PlayMusic(MusicData track) => PlayMusic(track, 0f);

    /// <summary>Crossfades to a track, starting it <paramref name="fromSeconds"/> in (used to pick the area music back up
    /// where combat interrupted it; ignored if the track is still fading out and just comes back).</summary>
    private void PlayMusic(MusicData track, float fromSeconds)
    {
        string id = TrackId(track);
        CrossfadeResult result = _fader.Request(id, track.FadeSeconds);
        if (result == CrossfadeResult.Unchanged) return;
        int oldCurrent = _currentSlot, oldPrevious = _previousSlot;
        if (result == CrossfadeResult.Resumed)
        {
            // The track that was fading out is coming back: it is still playing in its slot, so just swap the roles.
            _currentSlot = oldPrevious;
            _previousSlot = oldCurrent;
        }
        else
        {
            int slot = oldCurrent == 0 ? 1 : 0;
            AudioStreamPlayer? player = _music[slot];
            if (player == null) return;
            if (track.Loop && track.Stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
            player.Stop(); // a track that was still fading out in this slot is dropped
            if (oldPrevious >= 0 && oldPrevious != slot) _music[oldPrevious]?.Stop(); // the fader no longer tracks it
            player.Stream = track.Stream;
            player.VolumeDb = VolumeMath.SilenceDb;
            player.Play(Mathf.Max(0f, fromSeconds));
            _musicData[slot] = track;
            _previousSlot = oldCurrent;
            _currentSlot = slot;
        }
        TickMusic(0f);
    }

    /// <summary>Fades the music out (an area with no music keeps the current one; this is for scripts).</summary>
    public void StopMusic(float fadeSeconds = 1f)
    {
        if (_fader.Request(null, fadeSeconds) == CrossfadeResult.Unchanged) return;
        _previousSlot = _currentSlot;
        _currentSlot = -1;
        TickMusic(0f);
    }

    private void TickMusic(float dt)
    {
        _fader.Tick(dt);
        if (_currentSlot >= 0) SetTrackVolume(_currentSlot, _fader.CurrentGain);
        if (_previousSlot < 0) return;
        if (_fader.Previous != null)
        {
            SetTrackVolume(_previousSlot, _fader.PreviousGain);
            return;
        }
        _music[_previousSlot]?.Stop(); // fully faded out
        _previousSlot = -1;
    }

    private void SetTrackVolume(int slot, float gain)
    {
        if (_music[slot] is not { } p) return;
        p.VolumeDb = (_musicData[slot]?.VolumeDb ?? 0f) + VolumeMath.LinearToDb(gain);
    }

    // --- buses and volume ---------------------------------------------------------------------------------------

    /// <summary>Creates the Music / SFX / UI buses if default_bus_layout.tres isn't loaded (a safety net).</summary>
    private static void EnsureBuses()
    {
        foreach ((string name, string send) in AudioBuses.Required)
        {
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            AudioServer.AddBus();
            int index = AudioServer.BusCount - 1;
            AudioServer.SetBusName(index, name);
            AudioServer.SetBusSend(index, send);
        }
    }

    public void SetVolume(string bus, float slider)
    {
        float v = Mathf.Clamp(slider, 0f, 1f);
        Settings = bus switch
        {
            AudioBuses.Master => Settings with { Master = v },
            AudioBuses.Music => Settings with { Music = v },
            AudioBuses.Sfx => Settings with { Sfx = v },
            _ => Settings,
        };
        ApplySettings();
        SettingsChanged?.Invoke();
    }

    public float GetVolume(string bus) => bus switch
    {
        AudioBuses.Master => Settings.Master,
        AudioBuses.Music => Settings.Music,
        AudioBuses.Sfx => Settings.Sfx,
        _ => 1f,
    };

    /// <summary>Writes the current volumes to user://settings.cfg.</summary>
    public void SaveSettings() => AudioSettingsStore.Save(Settings);

    private void ApplySettings()
    {
        ApplyBus(AudioBuses.Master, Settings.Master);
        ApplyBus(AudioBuses.Music, Settings.Music);
        ApplyBus(AudioBuses.Sfx, Settings.Sfx);
    }

    private static void ApplyBus(string name, float slider)
    {
        int index = AudioServer.GetBusIndex(name);
        if (index < 0) return;
        AudioServer.SetBusVolumeDb(index, VolumeMath.SliderToDb(slider));
        AudioServer.SetBusMute(index, VolumeMath.IsSilent(slider));
    }
}
