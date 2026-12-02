using System;
using System.Globalization;

namespace Game.Core.Stats;

/// <summary>Human-readable stat names and values (tooltips and the stats panel).</summary>
public static class StatText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Name(StatId stat) => stat switch
    {
        StatId.MaxHealth => "Max health",
        StatId.Damage => "Damage",
        StatId.Armor => "Armor",
        StatId.MoveSpeed => "Move speed",
        _ => stat.ToString(),
    };

    /// <summary>A final stat value, e.g. "120" or "110%" for move speed.</summary>
    public static string Value(StatId stat, float value) => stat == StatId.MoveSpeed
        ? Number(value * 100f) + "%"
        : Number(value);

    /// <summary>"+4 Damage", "-5% Move speed", "+10% Armor".</summary>
    public static string Describe(StatModifier m)
    {
        // Move speed is itself a multiplier (base 1), so a flat 0.1 reads as +10%.
        bool asPercent = m.Kind == ModifierKind.Percent || m.Stat == StatId.MoveSpeed;
        float shown = asPercent ? m.Value * 100f : m.Value;
        string sign = shown >= 0f ? "+" : "-";
        return $"{sign}{Number(MathF.Abs(shown))}{(asPercent ? "%" : "")} {Name(m.Stat)}";
    }

    /// <summary>Whole numbers without decimals, others with one.</summary>
    public static string Number(float v)
    {
        float r = MathF.Round(v);
        return MathF.Abs(v - r) < 0.05f ? r.ToString("0", Inv) : v.ToString("0.#", Inv);
    }
}
