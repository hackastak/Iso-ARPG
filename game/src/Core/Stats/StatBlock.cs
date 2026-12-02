using System;
using System.Collections.Generic;

namespace Game.Core.Stats;

/// <summary>
/// Character stats. Kept deliberately small; add new ones at the end (the numbers are stored in .tres files).
/// </summary>
public enum StatId
{
    /// <summary>Hit points.</summary>
    MaxHealth = 0,
    /// <summary>Flat bonus added to every attack's base damage.</summary>
    Damage = 1,
    /// <summary>Damage reduction rating; see <see cref="Combat.DamageCalc.ArmorMultiplier"/>.</summary>
    Armor = 2,
    /// <summary>Multiplier on the body's own Speed (1 = 100 %).</summary>
    MoveSpeed = 3,
}

/// <summary>How a modifier combines: all Flat values are added to the base, then the sum of Percent values scales it.</summary>
public enum ModifierKind
{
    Flat = 0,
    /// <summary>0.1 = +10 %.</summary>
    Percent = 1,
}

/// <summary>One stat change, e.g. "+4 Damage" (Flat) or "+10 % Armor" (Percent).</summary>
public readonly record struct StatModifier(StatId Stat, ModifierKind Kind, float Value);

/// <summary>
/// Base stats plus named sources of modifiers (e.g. "equipment"). Final value =
/// (base + sum of Flat) * (1 + sum of Percent), then clamped per stat (<see cref="Clamp"/>).
/// Setting a source replaces everything that source contributed, so re-applying equipment is idempotent.
/// </summary>
public sealed class StatBlock
{
    private static readonly StatId[] AllStats = (StatId[])Enum.GetValues(typeof(StatId));
    public static IReadOnlyList<StatId> All => AllStats;

    private readonly Dictionary<StatId, float> _base = new();
    private readonly Dictionary<string, List<StatModifier>> _sources = new(StringComparer.Ordinal);

    /// <summary>Raised after any base value or source changes.</summary>
    public event Action? Changed;

    public float GetBase(StatId stat) => _base.TryGetValue(stat, out float v) ? v : 0f;

    public void SetBase(StatId stat, float value)
    {
        _base[stat] = value;
        Changed?.Invoke();
    }

    /// <summary>Replaces all modifiers from <paramref name="source"/>. Null or empty removes the source.</summary>
    public void SetSource(string source, IEnumerable<StatModifier>? modifiers)
    {
        ArgumentNullException.ThrowIfNull(source);
        var list = modifiers == null ? new List<StatModifier>() : new List<StatModifier>(modifiers);
        if (list.Count == 0) _sources.Remove(source);
        else _sources[source] = list;
        Changed?.Invoke();
    }

    public bool HasSource(string source) => _sources.ContainsKey(source);

    /// <summary>Final value with every source applied.</summary>
    public float Get(StatId stat)
    {
        float flat = 0f, pct = 0f;
        foreach (List<StatModifier> mods in _sources.Values)
            foreach (StatModifier m in mods)
            {
                if (m.Stat != stat || !float.IsFinite(m.Value)) continue;
                if (m.Kind == ModifierKind.Percent) pct += m.Value;
                else flat += m.Value;
            }
        return Clamp(stat, (GetBase(stat) + flat) * (1f + pct));
    }

    /// <summary>Keeps final values sane whatever the items say.</summary>
    public static float Clamp(StatId stat, float value) => stat switch
    {
        StatId.MaxHealth => MathF.Max(1f, value),
        StatId.Armor => MathF.Max(0f, value),
        StatId.MoveSpeed => Math.Clamp(value, 0.2f, 3f),
        _ => value,
    };
}
