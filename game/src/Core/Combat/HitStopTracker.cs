using System;

namespace Game.Core.Combat;

/// <summary>
/// Tracks hit-stop (a brief freeze on impact). Overlapping requests don't stack: the freeze lasts until the latest
/// end time, capped at <see cref="MaxDuration"/>. Tick with REAL (unscaled) time, since the game clock is frozen.
/// </summary>
public sealed class HitStopTracker
{
    public float Remaining { get; private set; }
    public bool Active => Remaining > 0f;

    /// <summary>Upper bound for a single freeze, so a burst of hits can't freeze the game for long.</summary>
    public float MaxDuration { get; set; }

    public HitStopTracker(float maxDuration = 0.15f) => MaxDuration = maxDuration;

    /// <summary>Requests a freeze of <paramref name="seconds"/>. Returns true if this started a new freeze.</summary>
    public bool Request(float seconds)
    {
        if (!(seconds > 0f)) return false;
        bool started = !Active;
        Remaining = MathF.Min(MathF.Max(Remaining, seconds), MathF.Max(0f, MaxDuration));
        return started && Active;
    }

    /// <summary>Advances by real time. Returns true on the tick the freeze ends (time to restore the time scale).</summary>
    public bool Tick(float realDt)
    {
        if (!Active) return false;
        Remaining = MathF.Max(0f, Remaining - MathF.Max(0f, realDt));
        return !Active;
    }

    public void Clear() => Remaining = 0f;
}
