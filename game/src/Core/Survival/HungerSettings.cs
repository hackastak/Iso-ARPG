using System;

namespace Game.Core.Survival;

/// <summary>
/// How hungry the player is, from best to worst. Decided by the hunger meter's fraction of its maximum and the
/// thresholds in <see cref="HungerSettings"/>. Add new levels at the end.
/// </summary>
public enum HungerLevel
{
    /// <summary>At or above <see cref="HungerSettings.WellFedAtOrAbove"/> (the optional well-fed bonus applies).</summary>
    WellFed = 0,
    /// <summary>Between peckish and well fed: nothing to worry about.</summary>
    Fed = 1,
    /// <summary>Below <see cref="HungerSettings.PeckishBelow"/>: a gentle reminder.</summary>
    Peckish = 2,
    /// <summary>Below <see cref="HungerSettings.HungryBelow"/>: eat soon (the clear warning).</summary>
    Hungry = 3,
    /// <summary>The meter is empty: health drains until you eat.</summary>
    Starving = 4,
}

/// <summary>
/// The tunable numbers of the hunger system (engine-free; the Godot <c>HungerData</c> resource builds one). Thresholds
/// are fractions of <see cref="Max"/> so they keep their meaning if the maximum changes. Every default here is a
/// first guess to be tuned in play.
/// </summary>
public sealed class HungerSettings
{
    public const float DefaultMax = 100f;
    public const float DefaultMinutesFullToEmpty = 10f;

    /// <summary>The meter's size (the number food restores is measured against it).</summary>
    public float Max { get; }
    /// <summary>Hunger lost per second while draining (<see cref="Max"/> / minutes / 60).</summary>
    public float DrainPerSecond { get; }
    /// <summary>Fraction (0..1): below this you are Peckish.</summary>
    public float PeckishBelow { get; }
    /// <summary>Fraction (0..1): below this you are Hungry. At most <see cref="PeckishBelow"/>.</summary>
    public float HungryBelow { get; }
    /// <summary>Fraction (0..1]: at or above this you are WellFed; above 1 turns the tier off. At least <see cref="PeckishBelow"/>.</summary>
    public float WellFedAtOrAbove { get; }
    /// <summary>Health lost per starvation tick while the meter is empty.</summary>
    public float StarvationDamage { get; }
    /// <summary>Seconds between starvation ticks (the first one comes this long after the meter empties).</summary>
    public float StarvationInterval { get; }

    public HungerSettings(
        float max = DefaultMax,
        float minutesFullToEmpty = DefaultMinutesFullToEmpty,
        float peckishBelow = 0.6f,
        float hungryBelow = 0.3f,
        float wellFedAtOrAbove = 0.85f,
        float starvationDamage = 2f,
        float starvationInterval = 3f)
    {
        if (!(max > 0f) || !float.IsFinite(max)) throw new ArgumentOutOfRangeException(nameof(max), "Max hunger must be positive.");
        if (!(minutesFullToEmpty > 0f) || !float.IsFinite(minutesFullToEmpty))
            throw new ArgumentOutOfRangeException(nameof(minutesFullToEmpty), "Minutes from full to empty must be positive.");
        if (!(hungryBelow >= 0f) || !(peckishBelow <= 1f) || hungryBelow > peckishBelow)
            throw new ArgumentException("Thresholds must satisfy 0 <= HungryBelow <= PeckishBelow <= 1.");
        if (!(wellFedAtOrAbove >= peckishBelow)) throw new ArgumentException("WellFedAtOrAbove must be at least PeckishBelow.");
        if (!(starvationDamage >= 0f) || !float.IsFinite(starvationDamage))
            throw new ArgumentOutOfRangeException(nameof(starvationDamage), "Starvation damage must be 0 or more.");
        if (!(starvationInterval > 0f) || !float.IsFinite(starvationInterval))
            throw new ArgumentOutOfRangeException(nameof(starvationInterval), "Starvation interval must be positive.");
        Max = max;
        DrainPerSecond = max / (minutesFullToEmpty * 60f);
        PeckishBelow = peckishBelow;
        HungryBelow = hungryBelow;
        WellFedAtOrAbove = wellFedAtOrAbove;
        StarvationDamage = starvationDamage;
        StarvationInterval = starvationInterval;
    }

    public float MinutesFullToEmpty => Max / DrainPerSecond / 60f;

    /// <summary>The level for a meter value (clamped into 0..Max). An empty meter is always Starving.</summary>
    public HungerLevel LevelFor(float current)
    {
        float c = float.IsNaN(current) ? Max : Math.Clamp(current, 0f, Max);
        if (c <= 0f) return HungerLevel.Starving;
        float f = c / Max;
        if (f < HungryBelow) return HungerLevel.Hungry;
        if (f < PeckishBelow) return HungerLevel.Peckish;
        if (f >= WellFedAtOrAbove) return HungerLevel.WellFed;
        return HungerLevel.Fed;
    }
}
