using System.Collections.Generic;
using Game.Core.Items;
using Game.Data;
using Godot;

namespace Game.Nodes.Items;

/// <summary>
/// Rolls a <see cref="LootTableData"/> and scatters the results as <see cref="ItemPickup"/>s. When the table has
/// RollRarity on, each equipment drop also rolls a rarity tier and affixes from <see cref="LootRulesData.Shared"/>.
/// </summary>
public static class LootDropper
{
    /// <summary>Drops loot around <paramref name="from"/>'s feet into its parent (the level). Returns how many stacks dropped.</summary>
    public static int Drop(Node2D from, LootTableData table, IRandomSource? rng = null)
    {
        Node? parent = from.GetParent();
        if (parent == null) return 0;
        IRandomSource random = rng ?? GodotRandom.Shared;
        (LootTable core, Dictionary<string, ItemData> byId) = table.Build();
        List<ItemStack> drops = core.Roll(random);
        LootRules? rules = table.RollRarity ? LootRulesData.SharedRules : null;
        for (int i = 0; i < drops.Count; i++)
        {
            if (!byId.TryGetValue(drops[i].ItemId, out ItemData? item)) continue;
            ItemRoll? roll = null;
            if (rules != null)
            {
                ItemDef def = item.ToDef();
                if (def.IsEquipment) roll = rules.Roll(def, random);
            }
            ItemPickup.Spawn(parent, item, drops[i].Count, from.GlobalPosition + Scatter(i, drops.Count), roll);
        }
        return drops.Count;
    }

    /// <summary>Spreads several drops in a small ground-plane ring so they don't overlap.</summary>
    public static Vector2 Scatter(int index, int count)
    {
        if (count <= 1) return new Vector2(0, 4);
        float a = Mathf.Tau * index / count + 0.4f;
        const float r = 16f;
        return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.5f);
    }
}
