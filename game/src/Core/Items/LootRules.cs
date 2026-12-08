using System;
using System.Collections.Generic;
using Game.Core.Stats;

namespace Game.Core.Items;

/// <summary>
/// A rarity tier (built from a <c>RarityData</c> resource): how many affixes an item of this tier rolls and how often
/// the tier is picked for a drop (<see cref="Weight"/> against the other tiers).
/// </summary>
public sealed class RarityDef
{
    public string Id { get; }
    public string Name { get; }
    public int MinAffixes { get; }
    public int MaxAffixes { get; }
    public float Weight { get; }

    public RarityDef(string id, string name, int minAffixes, int maxAffixes, float weight)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Rarity id must not be empty.", nameof(id));
        Id = id.Trim();
        Name = string.IsNullOrWhiteSpace(name) ? Id : name.Trim();
        MinAffixes = Math.Max(0, minAffixes);
        MaxAffixes = Math.Max(MinAffixes, maxAffixes);
        Weight = float.IsFinite(weight) ? MathF.Max(0f, weight) : 0f;
    }
}

/// <summary>
/// A possible random affix (built from an <c>AffixData</c> resource): a stat change whose value is rolled uniformly in
/// <see cref="Min"/>..<see cref="Max"/> (rounded to <see cref="Step"/>), only on equipment in <see cref="Slots"/>
/// (empty = every equip slot), picked by <see cref="Weight"/> against the other eligible affixes.
/// </summary>
public sealed class AffixDef
{
    public string Id { get; }
    public string Name { get; }
    public StatId Stat { get; }
    public ModifierKind Kind { get; }
    public float Min { get; }
    public float Max { get; }
    /// <summary>Rolled values are rounded to a multiple of this (0 = no rounding).</summary>
    public float Step { get; }
    public float Weight { get; }
    public IReadOnlyCollection<EquipSlot> Slots => _slots;

    private readonly HashSet<EquipSlot> _slots = new();

    public AffixDef(string id, string name, StatId stat, ModifierKind kind, float min, float max, float step = 0f,
        float weight = 1f, IEnumerable<EquipSlot>? slots = null)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Affix id must not be empty.", nameof(id));
        if (!float.IsFinite(min) || !float.IsFinite(max)) throw new ArgumentException($"Affix '{id}' needs finite values.", nameof(min));
        Id = id.Trim();
        Name = string.IsNullOrWhiteSpace(name) ? Id : name.Trim();
        Stat = stat;
        Kind = kind;
        Min = MathF.Min(min, max);
        Max = MathF.Max(min, max);
        Step = float.IsFinite(step) && step > 0f ? step : 0f;
        Weight = float.IsFinite(weight) ? MathF.Max(0f, weight) : 0f;
        if (slots != null)
            foreach (EquipSlot s in slots)
                if (s != EquipSlot.None) _slots.Add(s);
    }

    /// <summary>True if this affix can roll on an item in <paramref name="slot"/>.</summary>
    public bool Allows(EquipSlot slot) => slot != EquipSlot.None && (_slots.Count == 0 || _slots.Contains(slot));

    /// <summary>The value for a uniform roll <paramref name="t"/> in [0, 1): lerp Min..Max, rounded to Step, clamped.</summary>
    public float ValueAt(float t)
    {
        float v = Min + (Max - Min) * Math.Clamp(float.IsFinite(t) ? t : 0f, 0f, 1f);
        if (Step > 0f) v = MathF.Round(v / Step) * Step;
        v = Math.Clamp(v, Min, Max);
        return MathF.Round(v, 4); // keep saves tidy (0.05 instead of 0.049999997)
    }
}

/// <summary>
/// Rarity tiers and affixes (from <c>LootRulesData</c>), and the rolling: a weighted rarity pick, then that tier's number
/// of affixes picked by weight without duplicates from those allowed in the item's slot, each with a rolled value.
/// Only equipment rolls; a tier with no affixes gives no roll (a plain item). All randomness goes through
/// <see cref="IRandomSource"/>, so a seeded source gives the same drops every time.
/// </summary>
public sealed class LootRules
{
    private readonly List<RarityDef> _rarities = new();
    private readonly List<AffixDef> _affixes = new();

    public static LootRules Empty { get; } = new(Array.Empty<RarityDef>(), Array.Empty<AffixDef>());

    public IReadOnlyList<RarityDef> Rarities => _rarities;
    public IReadOnlyList<AffixDef> Affixes => _affixes;

    public LootRules(IEnumerable<RarityDef> rarities, IEnumerable<AffixDef> affixes)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (RarityDef r in rarities ?? throw new ArgumentNullException(nameof(rarities)))
        {
            if (r == null) continue;
            if (!seen.Add(r.Id)) throw new ArgumentException($"Duplicate rarity id '{r.Id}'.", nameof(rarities));
            _rarities.Add(r);
        }
        seen.Clear();
        foreach (AffixDef a in affixes ?? throw new ArgumentNullException(nameof(affixes)))
        {
            if (a == null) continue;
            if (!seen.Add(a.Id)) throw new ArgumentException($"Duplicate affix id '{a.Id}'.", nameof(affixes));
            _affixes.Add(a);
        }
    }

    /// <summary>What a plain item (no roll) shows as: the first tier without affixes, else the first tier, else null.</summary>
    public RarityDef? BaseRarity
    {
        get
        {
            foreach (RarityDef r in _rarities) if (r.MaxAffixes == 0) return r;
            return _rarities.Count > 0 ? _rarities[0] : null;
        }
    }

    public RarityDef? FindRarity(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (RarityDef r in _rarities) if (r.Id == id) return r;
        return null;
    }

    public AffixDef? FindAffix(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (AffixDef a in _affixes) if (a.Id == id) return a;
        return null;
    }

    /// <summary>The tier an item shows as: its roll's tier, or the base tier for plain items and unknown ids.</summary>
    public RarityDef? RarityOf(ItemRoll? roll) => (roll == null ? null : FindRarity(roll.RarityId)) ?? BaseRarity;

    /// <summary>Chance (0..1) that a drop is <paramref name="rarityId"/>.</summary>
    public float RarityChance(string rarityId)
    {
        float total = 0f, w = 0f;
        foreach (RarityDef r in _rarities)
        {
            total += r.Weight;
            if (r.Id == rarityId) w += r.Weight;
        }
        return total > 0f ? w / total : 0f;
    }

    /// <summary>Affixes that may roll on an item in <paramref name="slot"/> (with a positive weight), in data order.</summary>
    public List<AffixDef> EligibleAffixes(EquipSlot slot)
    {
        var list = new List<AffixDef>();
        foreach (AffixDef a in _affixes) if (a.Weight > 0f && a.Allows(slot)) list.Add(a);
        return list;
    }

    /// <summary>Weighted pick of a tier (one <see cref="IRandomSource.NextFloat"/>). Null when there are no tiers or weights.</summary>
    public RarityDef? RollRarity(IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        float total = 0f;
        foreach (RarityDef r in _rarities) total += r.Weight;
        if (total <= 0f) return null;
        float x = rng.NextFloat() * total;
        RarityDef? picked = null;
        foreach (RarityDef r in _rarities)
        {
            if (r.Weight <= 0f) continue;
            picked = r; // the last positive tier also catches float rounding at the very top
            if (x < r.Weight) break;
            x -= r.Weight;
        }
        return picked;
    }

    /// <summary>
    /// Picks <paramref name="count"/> different affixes for <paramref name="slot"/> by weight (fewer if fewer are
    /// eligible) and rolls each value. Uses one NextFloat for the pick and one for the value, per affix.
    /// </summary>
    public List<RolledAffix> RollAffixes(EquipSlot slot, int count, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        var result = new List<RolledAffix>();
        List<AffixDef> pool = EligibleAffixes(slot);
        while (result.Count < count && pool.Count > 0)
        {
            float total = 0f;
            foreach (AffixDef a in pool) total += a.Weight;
            float x = rng.NextFloat() * total;
            int index = pool.Count - 1;
            for (int i = 0; i < pool.Count; i++)
            {
                if (x < pool[i].Weight) { index = i; break; }
                x -= pool[i].Weight;
            }
            AffixDef picked = pool[index];
            pool.RemoveAt(index); // no duplicates
            result.Add(new RolledAffix(picked.Id, picked.Stat, picked.Kind, picked.ValueAt(rng.NextFloat())));
        }
        return result;
    }

    /// <summary>
    /// Rolls a fresh instance of <paramref name="def"/>: null for non-equipment, when there are no tiers, or when the
    /// tier rolled no affixes (a plain/Common item). Otherwise the tier id and its affixes.
    /// </summary>
    public ItemRoll? Roll(ItemDef def, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(def);
        ArgumentNullException.ThrowIfNull(rng);
        if (!def.IsEquipment) return null;
        RarityDef? tier = RollRarity(rng);
        if (tier == null || tier.MaxAffixes == 0) return null;
        int count = rng.NextInt(tier.MinAffixes, tier.MaxAffixes);
        List<RolledAffix> affixes = RollAffixes(def.Slot, count, rng);
        return affixes.Count == 0 ? null : new ItemRoll(tier.Id, affixes);
    }
}
