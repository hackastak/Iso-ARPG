using System;
using System.Collections.Generic;
using Game.Core.Items;
using Godot;

namespace Game.Data;

/// <summary>
/// Random drops, as data (sample: resources/loot/bandit_loot.tres, used by bandit.tres). Each roll picks one entry by
/// weight, or nothing with <see cref="NothingWeight"/>. Chance of an entry per roll = Weight / (NothingWeight + all Weights).
/// </summary>
[GlobalClass]
public partial class LootTableData : Resource
{
    [Export(PropertyHint.Range, "0,10,1")] public int Rolls { get; set; } = 1;
    [Export(PropertyHint.Range, "0,1000,0.1,or_greater")] public float NothingWeight { get; set; } = 0f;
    [Export] public Godot.Collections.Array<LootEntryData> Entries { get; set; } = new();
    /// <summary>
    /// Equipment from this table rolls a rarity tier and affixes from <see cref="LootRulesData.Shared"/>
    /// (resources/loot/loot_rules.tres). Off = always plain (Common) items.
    /// </summary>
    [Export] public bool RollRarity { get; set; } = false;

    /// <summary>Core table plus a lookup from item id back to the resource (for spawning pickups).</summary>
    public (LootTable Table, Dictionary<string, ItemData> ById) Build()
    {
        var entries = new List<LootEntry>();
        var byId = new Dictionary<string, ItemData>(StringComparer.Ordinal);
        foreach (LootEntryData? e in Entries)
        {
            if (e?.Item == null) continue;
            string id = e.Item.ResolvedId;
            entries.Add(new LootEntry(id, e.Weight, e.MinCount, e.MaxCount));
            byId[id] = e.Item;
        }
        return (new LootTable(entries, Rolls, NothingWeight), byId);
    }
}
