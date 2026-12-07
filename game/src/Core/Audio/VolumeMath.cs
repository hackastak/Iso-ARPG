using System;

namespace Game.Core.Audio;

/// <summary>Volume conversions. Sliders are linear amplitude 0..1 (1 = 0 dB, 0.5 = about -6 dB, 0 = silent).</summary>
public static class VolumeMath
{
    /// <summary>The floor: at or below this a bus is treated as silent (Godot's own floor is -80 dB).</summary>
    public const float SilenceDb = -80f;

    public static float LinearToDb(float linear)
    {
        if (!(linear > 0.0001f)) return SilenceDb;
        return MathF.Max(SilenceDb, 20f * MathF.Log10(linear));
    }

    public static float DbToLinear(float db) => db <= SilenceDb ? 0f : MathF.Pow(10f, db / 20f);

    /// <summary>Slider value (clamped to 0..1) to bus dB.</summary>
    public static float SliderToDb(float slider) => LinearToDb(Math.Clamp(slider, 0f, 1f));

    /// <summary>True if a slider value is effectively silent (the bus is muted rather than set to -80 dB).</summary>
    public static bool IsSilent(float slider) => !(slider > 0.0001f);
}
