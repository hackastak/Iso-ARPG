using Game.Core.Audio;
using Godot;

namespace Game.Data;

/// <summary>
/// A sound cue: one or more audio streams (one is picked at random per play, never the same twice running) plus how to
/// play them: volume and pitch variance, a cooldown, a voice limit, the bus and whether it is positional in the world.
/// Cues are listed in an <see cref="AudioLibraryData"/> under their <see cref="Id"/>; game code plays them by id
/// (<see cref="CueIds"/>). Setting-agnostic: swap the streams to re-theme a sound. See docs/audio.md.
/// </summary>
[GlobalClass]
public partial class SfxData : Resource
{
    /// <summary>Stable cue id, unique in the library (game code names these; see Game.Core.Audio.CueIds).</summary>
    [Export] public string Id { get; set; } = "";

    /// <summary>Variants; one is chosen at random each time (needs at least one).</summary>
    [Export] public Godot.Collections.Array<AudioStream> Streams { get; set; } = new();

    [ExportGroup("Mix")]
    /// <summary>Base volume of this cue in dB (before the bus).</summary>
    [Export(PropertyHint.Range, "-40,12,0.1")] public float VolumeDb { get; set; }
    /// <summary>Each play is randomly this many dB louder or quieter.</summary>
    [Export(PropertyHint.Range, "0,12,0.1")] public float VolumeVarianceDb { get; set; }
    [Export(PropertyHint.Range, "0.25,4,0.01")] public float PitchMin { get; set; } = 1f;
    [Export(PropertyHint.Range, "0.25,4,0.01")] public float PitchMax { get; set; } = 1f;
    /// <summary>The Sfx bus (world sounds) or the Ui bus (menus, toasts). Both obey the SFX volume.</summary>
    [Export] public CueBus Bus { get; set; } = CueBus.Sfx;

    [ExportGroup("Limits")]
    /// <summary>Seconds that must pass between two plays of this cue (stops machine-gun repeats).</summary>
    [Export(PropertyHint.Range, "0,5,0.01")] public float Cooldown { get; set; }
    /// <summary>At most this many copies sound at once (0 = unlimited).</summary>
    [Export(PropertyHint.Range, "0,32,1")] public int MaxVoices { get; set; } = 4;

    [ExportGroup("Position")]
    /// <summary>True: heard from a spot in the world (panned and quieter with distance) when played at a position.
    /// False: flat, as for the UI.</summary>
    [Export] public bool Positional { get; set; } = true;
    /// <summary>Pixels from the listener beyond which a positional cue is silent.</summary>
    [Export(PropertyHint.Range, "50,4000,10")] public float MaxDistance { get; set; } = 900f;

    public CueDef ToCore() => new(Id, Streams.Count, VolumeDb, VolumeVarianceDb, PitchMin, PitchMax, Cooldown, MaxVoices, Bus,
        Positional, MaxDistance);
}
