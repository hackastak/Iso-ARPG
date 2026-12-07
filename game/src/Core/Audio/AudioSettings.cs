using System;

namespace Game.Core.Audio;

/// <summary>The player's volume settings, 0..1 linear sliders. Stored in the settings file's [audio] section, never in a save.</summary>
public sealed record AudioSettings(float Master, float Music, float Sfx)
{
    public const string Section = "audio";

    public static AudioSettings Default { get; } = new(0.8f, 0.6f, 0.8f);

    /// <summary>The same values clamped to 0..1 (NaN becomes the default).</summary>
    public AudioSettings Clamped() => new(Clamp(Master, Default.Master), Clamp(Music, Default.Music), Clamp(Sfx, Default.Sfx));

    public static AudioSettings Read(SettingsFile file) => new AudioSettings(
        file.GetFloat(Section, "master", Default.Master),
        file.GetFloat(Section, "music", Default.Music),
        file.GetFloat(Section, "sfx", Default.Sfx)).Clamped();

    public void Write(SettingsFile file)
    {
        AudioSettings c = Clamped();
        file.SetFloat(Section, "master", c.Master);
        file.SetFloat(Section, "music", c.Music);
        file.SetFloat(Section, "sfx", c.Sfx);
    }

    private static float Clamp(float v, float fallback) => float.IsFinite(v) ? Math.Clamp(v, 0f, 1f) : fallback;
}
