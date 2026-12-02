using System;

namespace Game.Core.Combat;

/// <summary>Damage maths: raw damage, multipliers (armour) and flat reductions.</summary>
public static class DamageCalc
{
    /// <summary>
    /// Final damage = max(0, raw * multiplier - flatReduction). NaN or negative inputs count as 0.
    /// </summary>
    public static float Compute(float raw, float multiplier = 1f, float flatReduction = 0f)
    {
        if (!(raw > 0f) || !(multiplier > 0f)) return 0f;
        float reduction = flatReduction > 0f ? flatReduction : 0f;
        return MathF.Max(0f, raw * multiplier - reduction);
    }

    /// <summary>
    /// Damage taken multiplier for an armour rating: 100 / (100 + armour). 0 armour = 1 (full damage), 25 = 0.8,
    /// 100 = 0.5. Never reaches zero, so armour has diminishing returns. Negative/NaN armour counts as 0.
    /// </summary>
    public static float ArmorMultiplier(float armor)
    {
        float a = armor > 0f ? armor : 0f;
        return 100f / (100f + a);
    }

    /// <summary>Whole number shown in floating damage numbers (at least 1 for any non-zero hit).</summary>
    public static int DisplayValue(float damage)
    {
        if (!(damage > 0f)) return 0;
        return Math.Max(1, (int)MathF.Round(damage));
    }
}
