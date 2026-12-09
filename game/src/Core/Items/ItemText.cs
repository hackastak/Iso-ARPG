using System.Collections.Generic;
using Game.Core.Stats;

namespace Game.Core.Items;

/// <summary>Tooltip text for items (engine-free so it can be tested).</summary>
public static class ItemText
{
    public static string SlotName(EquipSlot slot) => slot switch
    {
        EquipSlot.MainHand => "Main hand",
        EquipSlot.OffHand => "Off hand",
        EquipSlot.Head => "Head",
        EquipSlot.Body => "Body",
        EquipSlot.Hands => "Hands",
        EquipSlot.Feet => "Feet",
        _ => "",
    };

    /// <summary>Second line of a tooltip: "Equipment (Main hand)", "Consumable", "Material".</summary>
    public static string Kind(ItemDef def) => def.IsEquipment ? $"Equipment ({SlotName(def.Slot)})" : def.Category.ToString();

    /// <summary>
    /// Second line with the rarity for equipment: "Magic Equipment (Main hand)". Plain equipment shows the base tier
    /// ("Common ...") when <paramref name="rules"/> has one; non-equipment never shows a rarity.
    /// </summary>
    public static string Kind(ItemDef def, ItemRoll? roll, LootRules? rules)
    {
        if (!def.IsEquipment) return Kind(def);
        string? tier = rules?.RarityOf(roll)?.Name ?? (roll != null ? roll.RarityId : null);
        return string.IsNullOrEmpty(tier) ? Kind(def) : $"{tier} {Kind(def)}";
    }

    /// <summary>The rolled affix lines of an item ("+3 Damage", "+12 Max health"), in roll order.</summary>
    public static List<string> AffixLines(ItemRoll? roll)
    {
        var lines = new List<string>();
        if (roll == null) return lines;
        foreach (RolledAffix a in roll.Affixes) lines.Add(StatText.Describe(a.ToModifier()));
        return lines;
    }

    /// <summary>All tooltip lines: name, kind, effects, stack size, description.</summary>
    public static List<string> Lines(ItemDef def, int count = 1) => Lines(def, count, null, null);

    /// <summary>
    /// All tooltip lines for an item instance: name, kind (with rarity), base effects, rolled affixes, stack size,
    /// description. The first line is the name (the UI colours it by rarity).
    /// </summary>
    public static List<string> Lines(ItemDef def, int count, ItemRoll? roll, LootRules? rules)
    {
        var lines = new List<string> { count > 1 ? $"{def.Name} x{count}" : def.Name, rules == null && roll == null ? Kind(def) : Kind(def, roll, rules) };
        foreach (StatModifier m in def.Modifiers) lines.Add(StatText.Describe(m));
        lines.AddRange(AffixLines(roll));
        if (def.HealAmount > 0f) lines.Add($"Restores {StatText.Number(def.HealAmount)} health");
        if (def.HungerRestore > 0f) lines.Add(Survival.HungerText.TooltipLine(def.HungerRestore));
        if (def.IsPlaceable) lines.Add("Right-click to set it up here");
        if (def.MaxStack > 1) lines.Add($"Stacks to {def.MaxStack}");
        if (!string.IsNullOrWhiteSpace(def.Description)) lines.Add(def.Description.Trim());
        return lines;
    }
}
