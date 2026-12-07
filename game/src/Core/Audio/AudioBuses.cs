namespace Game.Core.Audio;

/// <summary>Names of the audio buses in default_bus_layout.tres. UI sends to SFX (so the SFX slider covers it), SFX and
/// Music send to Master.</summary>
public static class AudioBuses
{
    public const string Master = "Master";
    public const string Music = "Music";
    public const string Sfx = "SFX";
    public const string Ui = "UI";

    /// <summary>The buses the engine adapter creates if the layout file lacks them: (name, send).</summary>
    public static readonly (string Name, string Send)[] Required =
    {
        (Music, Master),
        (Sfx, Master),
        (Ui, Sfx),
    };
}

/// <summary>Which bus a sound cue plays on (the cue's own choice; see <see cref="AudioBuses"/>).</summary>
public enum CueBus { Sfx, Ui }
