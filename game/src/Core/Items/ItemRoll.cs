using System;
using System.Collections.Generic;
using Game.Core.Stats;

namespace Game.Core.Items;

/// <summary>
/// One rolled affix on an item instance: which affix it came from and the exact stat change it rolled. The stat,
/// kind and value are stored (not looked up again), so an item keeps its numbers even if the affix data is retuned.
/// </summary>
public readonly record struct RolledAffix(string AffixId, StatId Stat, ModifierKind Kind, float Value)
{
    public StatModifier ToModifier() => new(Stat, Kind, Value);
}

/// <summary>
/// The random part of one item instance: its rarity tier id and rolled affixes. Items without a roll (null) are plain
/// base items and show as the base rarity (Common). Value equality, so two stacks only merge when their rolls match.
/// </summary>
public sealed class ItemRoll : IEquatable<ItemRoll>
{
    public string RarityId { get; }
    public IReadOnlyList<RolledAffix> Affixes { get; }

    public ItemRoll(string rarityId, IEnumerable<RolledAffix>? affixes = null)
    {
        RarityId = (rarityId ?? "").Trim();
        Affixes = affixes == null ? Array.Empty<RolledAffix>() : new List<RolledAffix>(affixes);
    }

    /// <summary>The stat modifiers the affixes add while the item is equipped.</summary>
    public IEnumerable<StatModifier> Modifiers()
    {
        foreach (RolledAffix a in Affixes) yield return a.ToModifier();
    }

    public bool Equals(ItemRoll? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (!string.Equals(RarityId, other.RarityId, StringComparison.Ordinal) || Affixes.Count != other.Affixes.Count) return false;
        for (int i = 0; i < Affixes.Count; i++)
            if (!Affixes[i].Equals(other.Affixes[i])) return false;
        return true;
    }

    public override bool Equals(object? obj) => obj is ItemRoll r && Equals(r);

    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(RarityId, StringComparer.Ordinal);
        foreach (RolledAffix a in Affixes) h.Add(a);
        return h.ToHashCode();
    }

    public override string ToString() => $"{RarityId}[{string.Join(", ", Affixes)}]";
}
