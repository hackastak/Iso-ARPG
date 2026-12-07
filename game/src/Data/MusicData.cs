using Godot;

namespace Game.Data;

/// <summary>
/// A background music track. Set on an <see cref="AreaData"/> (Music): entering the area crossfades to it. Areas that
/// share the same track (same <see cref="Id"/>) keep it playing without a restart. Setting-agnostic. See docs/audio.md.
/// </summary>
[GlobalClass]
public partial class MusicData : Resource
{
    /// <summary>Stable track id, unique among tracks (two areas with the same id share one continuous track).</summary>
    [Export] public string Id { get; set; } = "";
    [Export] public AudioStream? Stream { get; set; }
    /// <summary>Track level in dB, to even out tracks that were mastered at different loudness.</summary>
    [Export(PropertyHint.Range, "-40,12,0.1")] public float VolumeDb { get; set; }
    /// <summary>Seconds the crossfade into this track takes (0 = cut).</summary>
    [Export(PropertyHint.Range, "0,10,0.1")] public float FadeSeconds { get; set; } = 2f;
    /// <summary>Loop the stream (OGG streams only; the file may also loop through its import settings).</summary>
    [Export] public bool Loop { get; set; } = true;
}
