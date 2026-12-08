using System.Collections.Generic;
using Game.Core.Items;
using Game.Core.Stats;
using Godot;

namespace Game.Data;

/// <summary>
/// A random affix, as data (resources/loot/affixes/*.tres, listed in resources/loot/loot_rules.tres): one stat change
/// whose value rolls between <see cref="MinValue"/> and <see cref="MaxValue"/>, only on equipment in the ticked
/// <see cref="Slots"/> (none ticked = any slot).
/// </summary>
[GlobalClass]
public partial class AffixData : Resource
{
    /// <summary>Stable id stored in save files. Don't rename it once saves exist.</summary>
    [Export] public string Id { get; set; } = "";
    /// <summary>Name for designers and logs (tooltips show the stat line, e.g. "+3 Damage").</summary>
    [Export] public string DisplayName { get; set; } = "Affix";
    [Export] public StatId Stat { get; set; } = StatId.Damage;
    /// <summary>Flat is added to the base; Percent (0.1 = +10 %) scales it. Move speed is a multiplier, so Flat 0.05 = +5 %.</summary>
    [Export] public ModifierKind Kind { get; set; } = ModifierKind.Flat;
    [Export(PropertyHint.Range, "-1000,1000,0.01,or_greater,or_less")] public float MinValue { get; set; } = 1f;
    [Export(PropertyHint.Range, "-1000,1000,0.01,or_greater,or_less")] public float MaxValue { get; set; } = 3f;
    /// <summary>Rolled values are rounded to a multiple of this (1 = whole numbers, 0.01 for move speed, 0 = none).</summary>
    [Export(PropertyHint.Range, "0,100,0.01")] public float Step { get; set; } = 1f;
    /// <summary>Relative chance against the other affixes allowed on the same item.</summary>
    [Export(PropertyHint.Range, "0,1000,0.1,or_greater")] public float Weight { get; set; } = 1f;
    /// <summary>Equip slots this affix can roll on (bit flags in <see cref="EquipSlot"/> order). None ticked = all.</summary>
    [Export(PropertyHint.Flags, "MainHand,OffHand,Head,Body,Hands,Feet")] public int Slots { get; set; } = 0;

    public string ResolvedId => !string.IsNullOrWhiteSpace(Id) ? Id.Trim() : ResourcePath.GetFile().GetBaseName();

    /// <summary>The ticked slots (bit 0 = MainHand ... bit 5 = Feet).</summary>
    public static List<EquipSlot> SlotsFromFlags(int flags)
    {
        var list = new List<EquipSlot>();
        for (int bit = 0; bit < 6; bit++)
            if ((flags & (1 << bit)) != 0) list.Add((EquipSlot)(bit + 1));
        return list;
    }

    public AffixDef ToDef() => new(ResolvedId, DisplayName, Stat, Kind, MinValue, MaxValue, Step, Weight, SlotsFromFlags(Slots));
}
