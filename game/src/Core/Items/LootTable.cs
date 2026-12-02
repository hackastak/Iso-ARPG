using System;
using System.Collections.Generic;

namespace Game.Core.Items;

/// <summary>Random numbers for loot (and anything else random in the core). Tests pass a scripted source.</summary>
public interface IRandomSource
{
    /// <summary>Uniform in [0, 1).</summary>
    float NextFloat();
    /// <summary>Uniform integer in [min, max] (both inclusive).</summary>
    int NextInt(int minInclusive, int maxInclusive);
}

/// <summary><see cref="System.Random"/>-backed source, optionally seeded for reproducible drops.</summary>
public sealed class SeededRandom : IRandomSource
{
    private readonly Random _rng;
    public SeededRandom(int? seed = null) => _rng = seed is { } s ? new Random(s) : new Random();
    public float NextFloat() => (float)_rng.NextDouble();
    public int NextInt(int minInclusive, int maxInclusive)
        => maxInclusive <= minInclusive ? minInclusive : _rng.Next(minInclusive, maxInclusive + 1);
}

/// <summary>One possible drop: an item, its relative weight, and how many drop when picked.</summary>
public readonly record struct LootEntry(string ItemId, float Weight, int MinCount = 1, int MaxCount = 1);

/// <summary>
/// Weighted random drops. Each of <see cref="Rolls"/> rolls picks one outcome with probability weight / total, where
/// total = <see cref="NothingWeight"/> + the sum of entry weights; the "nothing" outcome drops nothing.
/// Results with the same item are merged.
/// </summary>
public sealed class LootTable
{
    public IReadOnlyList<LootEntry> Entries { get; }
    public int Rolls { get; }
    public float NothingWeight { get; }

    public LootTable(IEnumerable<LootEntry> entries, int rolls = 1, float nothingWeight = 0f)
    {
        var list = new List<LootEntry>();
        foreach (LootEntry e in entries ?? throw new ArgumentNullException(nameof(entries)))
        {
            if (string.IsNullOrWhiteSpace(e.ItemId)) throw new ArgumentException("Loot entry has no item id.");
            int min = Math.Max(1, e.MinCount);
            list.Add(e with
            {
                Weight = float.IsFinite(e.Weight) ? MathF.Max(0f, e.Weight) : 0f,
                MinCount = min,
                MaxCount = Math.Max(min, e.MaxCount),
            });
        }
        Entries = list;
        Rolls = Math.Max(0, rolls);
        NothingWeight = float.IsFinite(nothingWeight) ? MathF.Max(0f, nothingWeight) : 0f;
    }

    public float TotalWeight
    {
        get
        {
            float t = NothingWeight;
            foreach (LootEntry e in Entries) t += e.Weight;
            return t;
        }
    }

    /// <summary>Chance (0..1) that one roll picks <paramref name="itemId"/>.</summary>
    public float ChancePerRoll(string itemId)
    {
        float total = TotalWeight, w = 0f;
        if (total <= 0f) return 0f;
        foreach (LootEntry e in Entries) if (e.ItemId == itemId) w += e.Weight;
        return w / total;
    }

    public List<ItemStack> Roll(IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        var result = new List<ItemStack>();
        float total = TotalWeight;
        if (total <= 0f) return result;

        for (int roll = 0; roll < Rolls; roll++)
        {
            float r = rng.NextFloat() * total;
            if (r < NothingWeight) continue;
            r -= NothingWeight;

            LootEntry? picked = null;
            foreach (LootEntry e in Entries)
            {
                if (e.Weight <= 0f) continue;
                picked = e; // last positive entry also catches float rounding at the very top
                if (r < e.Weight) break;
                r -= e.Weight;
            }
            if (picked is not { } p) continue;
            Merge(result, p.ItemId, rng.NextInt(p.MinCount, p.MaxCount));
        }
        return result;
    }

    private static void Merge(List<ItemStack> list, string id, int count)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].ItemId == id)
            {
                list[i] = list[i] with { Count = list[i].Count + count };
                return;
            }
        list.Add(new ItemStack(id, count));
    }
}
