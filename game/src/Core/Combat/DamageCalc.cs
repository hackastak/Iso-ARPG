using System;

namespace Game.Core.Combat;

/// <summary>Damage maths. Kept tiny on purpose; stats/armour arrive with phase 4.</summary>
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

    /// <summary>Whole number shown in floating damage numbers (at least 1 for any non-zero hit).</summary>
    public static int DisplayValue(float damage)
    {
        if (!(damage > 0f)) return 0;
        return Math.Max(1, (int)MathF.Round(damage));
    }
}
