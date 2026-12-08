using System.Collections.Generic;
using Game.Core.Audio;
using Godot;

namespace Game.Data;

/// <summary>The sound library: every <see cref="SfxData"/> cue the game can play, looked up by id. The shipped one is
/// resources/audio/audio_library.tres (loaded by the AudioDirector). See docs/audio.md.</summary>
[GlobalClass]
public partial class AudioLibraryData : Resource
{
    [Export] public Godot.Collections.Array<SfxData> Cues { get; set; } = new();

    [ExportGroup("Combat music")]
    /// <summary>The combat track for every area that has no <see cref="AreaData.CombatMusic"/> of its own. Empty = no combat music.</summary>
    [Export] public MusicData? DefaultCombatMusic { get; set; }
    /// <summary>Seconds with no aggroed enemy before the music crossfades back to the area's track.</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float CombatHoldSeconds { get; set; } = 5f;
    /// <summary>Seconds an enemy must stay aggroed before the combat music starts (a passing growl doesn't count).</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float CombatEnterDelay { get; set; } = 0.3f;

    /// <summary>Id to cue (the first one wins if an id is repeated; validation reports repeats).</summary>
    public Dictionary<string, SfxData> ByCueId()
    {
        var map = new Dictionary<string, SfxData>();
        foreach (SfxData cue in Cues)
            if (cue != null && !string.IsNullOrEmpty(cue.Id)) map.TryAdd(cue.Id, cue);
        return map;
    }

    /// <summary>Problems with the cues (see <see cref="CueValidation"/>) and with required ids that are missing.</summary>
    public List<string> Validate()
    {
        var core = new List<CueDef>();
        foreach (SfxData cue in Cues)
            if (cue != null) core.Add(cue.ToCore());
        List<string> errors = CueValidation.Validate(core);
        foreach (string id in CueValidation.Missing(ByCueId().Keys, CueIds.All)) errors.Add($"missing cue '{id}' (used by the game code)");
        return errors;
    }
}
