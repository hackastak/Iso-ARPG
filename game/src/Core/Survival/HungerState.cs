using System;

namespace Game.Core.Survival;

/// <summary>What one <see cref="HungerState.Tick"/> did.</summary>
/// <param name="Previous">The level before the tick.</param>
/// <param name="Level">The level after it.</param>
/// <param name="Damage">Health to take off the player for starvation ticks that came due (0 almost always).</param>
public readonly record struct HungerTick(HungerLevel Previous, HungerLevel Level, float Damage)
{
    public bool LevelChanged => Previous != Level;
    public bool Worsened => Level > Previous;
}

/// <summary>
/// The hunger meter: drains over time, is refilled by food, and at zero starves (damage ticks). Engine-free; the Godot
/// <c>HungerController</c> feeds it time, applies the damage it reports and publishes the level changes. The
/// meter starts full. It never touches health itself and doesn't know about death: the caller doesn't tick it while
/// the player is dead.
/// </summary>
public sealed class HungerState
{
    /// <summary>The most starvation ticks one call to <see cref="Tick"/> will report (a huge frame can't one-shot the player).</summary>
    public const int MaxTicksPerCall = 5;

    public HungerSettings Settings { get; }
    public float Current { get; private set; }
    public HungerLevel Level { get; private set; }

    /// <summary>Seconds into the current starvation interval (only counts while the meter is empty).</summary>
    public float StarvationTimer { get; private set; }

    public HungerState(HungerSettings? settings = null)
    {
        Settings = settings ?? new HungerSettings();
        Current = Settings.Max;
        Level = Settings.LevelFor(Current);
    }

    public float Max => Settings.Max;
    public float Fraction => Current / Settings.Max;
    public bool IsEmpty => Current <= 0f;
    public bool IsStarving => Level == HungerLevel.Starving;

    /// <summary>
    /// Advances time by <paramref name="dt"/> seconds. While <paramref name="paused"/> (a conversation, say) nothing
    /// drains and no starvation tick comes due. Otherwise the meter drains, clamped at 0, and while it is empty a
    /// starvation tick falls due every <see cref="HungerSettings.StarvationInterval"/> seconds (the first one a full
    /// interval after the meter empties). Reports the level change, if any, and the starvation damage that came due.
    /// </summary>
    public HungerTick Tick(float dt, bool paused = false)
    {
        HungerLevel before = Level;
        if (paused || !(dt > 0f) || !float.IsFinite(dt)) return new HungerTick(before, before, 0f);

        float damage = 0f;
        if (Current > 0f)
        {
            float drained = Settings.DrainPerSecond * dt;
            if (drained < Current) Current -= drained;
            else
            {
                // The meter empties part-way through this tick; the rest of the time starts the starvation timer.
                float leftover = dt - Current / Settings.DrainPerSecond;
                Current = 0f;
                StarvationTimer = Math.Max(0f, leftover);
            }
        }
        else StarvationTimer += dt;

        if (Current <= 0f)
        {
            int ticks = 0;
            while (StarvationTimer >= Settings.StarvationInterval)
            {
                StarvationTimer -= Settings.StarvationInterval;
                if (ticks < MaxTicksPerCall) { damage += Settings.StarvationDamage; ticks++; }
            }
        }

        Level = Settings.LevelFor(Current);
        return new HungerTick(before, Level, damage);
    }

    /// <summary>Adds hunger (eating), clamped to the maximum. Returns how much was actually added (0 if full or amount &lt;= 0).</summary>
    public float Restore(float amount)
    {
        if (!(amount > 0f) || !float.IsFinite(amount)) return 0f;
        float added = Math.Min(amount, Settings.Max - Current);
        Current += added;
        if (Current > 0f) StarvationTimer = 0f;
        Level = Settings.LevelFor(Current);
        return added;
    }

    /// <summary>Sets the meter directly (loading a save, debug keys), clamped to 0..Max. NaN means full. Restarts the starvation timer.</summary>
    public void Set(float value)
    {
        Current = float.IsNaN(value) ? Settings.Max : Math.Clamp(value, 0f, Settings.Max);
        StarvationTimer = 0f;
        Level = Settings.LevelFor(Current);
    }

    /// <summary>Sets the meter as a fraction of the maximum (0..1); saves store this so retuning the maximum keeps the proportion.</summary>
    public void SetFraction(float fraction) => Set(float.IsNaN(fraction) ? Settings.Max : Math.Clamp(fraction, 0f, 1f) * Settings.Max);

    /// <summary>Back to full.</summary>
    public void Reset() => Set(Settings.Max);
}
