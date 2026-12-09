using System;

namespace Game.Core.Combat;

/// <summary>Result of <see cref="HealthState.ApplyDamage"/>.</summary>
public readonly record struct DamageResult(bool Applied, float Amount, bool Died)
{
    public static readonly DamageResult Ignored = new(false, 0f, false);
}

/// <summary>
/// Hit points with optional invulnerability frames. Engine-free; the Godot <c>Health</c> node wraps one and turns
/// results into signals.
/// </summary>
public sealed class HealthState
{
    public float Max { get; private set; }
    public float Current { get; private set; }
    public bool IsDead => Current <= 0f;

    /// <summary>Seconds of invulnerability left (counts down in <see cref="Tick"/>).</summary>
    public float InvulnerableTime { get; private set; }
    public bool IsInvulnerable => InvulnerableTime > 0f;

    public HealthState(float max)
    {
        if (!(max > 0f)) throw new ArgumentOutOfRangeException(nameof(max), "Max health must be positive.");
        Max = max;
        Current = max;
    }

    /// <summary>
    /// Applies damage unless dead, invulnerable or amount &lt;= 0. On a successful non-lethal hit, starts
    /// <paramref name="invulnerabilityAfterHit"/> seconds of invulnerability.
    /// </summary>
    public DamageResult ApplyDamage(float amount, float invulnerabilityAfterHit = 0f)
    {
        if (IsDead || IsInvulnerable || !(amount > 0f)) return DamageResult.Ignored;
        float dealt = MathF.Min(amount, Current);
        Current -= dealt;
        if (Current <= 0f)
        {
            Current = 0f;
            return new DamageResult(true, dealt, true);
        }
        if (invulnerabilityAfterHit > 0f) InvulnerableTime = invulnerabilityAfterHit;
        return new DamageResult(true, dealt, false);
    }

    /// <summary>
    /// Damage that nothing blocks: it ignores invulnerability and doesn't start any (starvation, for example, must
    /// still tick right after a hit). Armour is the caller's business and isn't applied either. No-op when dead or
    /// amount &lt;= 0. Can kill.
    /// </summary>
    public DamageResult ApplyUnblockableDamage(float amount)
    {
        if (IsDead || !(amount > 0f) || !float.IsFinite(amount)) return DamageResult.Ignored;
        float dealt = MathF.Min(amount, Current);
        Current -= dealt;
        if (Current <= 0f)
        {
            Current = 0f;
            return new DamageResult(true, dealt, true);
        }
        return new DamageResult(true, dealt, false);
    }

    /// <summary>Heals living targets up to <see cref="Max"/>. Returns the amount actually healed.</summary>
    public float Heal(float amount)
    {
        if (IsDead || !(amount > 0f)) return 0f;
        float healed = MathF.Min(amount, Max - Current);
        Current += healed;
        return healed;
    }

    /// <summary>
    /// Changes the maximum without a full refill (equipment): gaining max health heals by the gain, losing it removes
    /// the same amount, but never below 1 (changing gear can't kill). Dead stays dead.
    /// </summary>
    public void SetMax(float newMax)
    {
        if (!(newMax > 0f)) throw new ArgumentOutOfRangeException(nameof(newMax), "Max health must be positive.");
        float delta = newMax - Max;
        Max = newMax;
        if (IsDead) return;
        Current = Math.Clamp(Current + delta, MathF.Min(1f, Max), Max);
    }

    /// <summary>Sets current health directly (loading a save), clamped to [min(1, Max), Max]. NaN means full.</summary>
    public void SetCurrent(float value)
    {
        Current = float.IsNaN(value) ? Max : Math.Clamp(value, MathF.Min(1f, Max), Max);
        InvulnerableTime = 0f;
    }

    public void Tick(float dt)
    {
        if (InvulnerableTime > 0f) InvulnerableTime = MathF.Max(0f, InvulnerableTime - dt);
    }

    /// <summary>Back to full health, no invulnerability. Optionally changes the maximum.</summary>
    public void Reset(float? newMax = null)
    {
        if (newMax is { } m)
        {
            if (!(m > 0f)) throw new ArgumentOutOfRangeException(nameof(newMax));
            Max = m;
        }
        Current = Max;
        InvulnerableTime = 0f;
    }
}
