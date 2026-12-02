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

    /// <summary>All tooltip lines: name, kind, effects, stack size, description.</summary>
    public static List<string> Lines(ItemDef def, int count = 1)
    {
        var lines = new List<string> { count > 1 ? $"{def.Name} x{count}" : def.Name, Kind(def) };
        foreach (StatModifier m in def.Modifiers) lines.Add(StatText.Describe(m));
        if (def.HealAmount > 0f) lines.Add($"Restores {StatText.Number(def.HealAmount)} health");
        if (def.MaxStack > 1) lines.Add($"Stacks to {def.MaxStack}");
        if (!string.IsNullOrWhiteSpace(def.Description)) lines.Add(def.Description.Trim());
        return lines;
    }
}
