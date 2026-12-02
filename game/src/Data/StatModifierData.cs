using Game.Core.Stats;
using Godot;

namespace Game.Data;

/// <summary>One stat change on an item, e.g. Damage / Flat / 4 = "+4 Damage". Used inside <see cref="ItemData.Modifiers"/>.</summary>
[GlobalClass]
public partial class StatModifierData : Resource
{
    [Export] public StatId Stat { get; set; } = StatId.Damage;
    /// <summary>Flat is added to the base; Percent (0.1 = +10 %) scales the result. Move speed is a multiplier, so a
    /// Flat 0.1 on it already means +10 %.</summary>
    [Export] public ModifierKind Kind { get; set; } = ModifierKind.Flat;
    [Export(PropertyHint.Range, "-1000,1000,0.01,or_greater,or_less")] public float Value { get; set; } = 1f;

    public StatModifier ToCore() => new(Stat, Kind, Value);
}
