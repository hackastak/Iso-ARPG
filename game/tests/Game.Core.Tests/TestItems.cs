using Game.Core.Items;
using Game.Core.Stats;

namespace Game.Core.Tests;

/// <summary>A small medieval-survival catalog shared by the phase 4 tests.</summary>
internal static class TestItems
{
    public static ItemCatalog Catalog() => new(new[]
    {
        new ItemDef("bread", "Bread", ItemCategory.Consumable, maxStack: 10, healAmount: 20, description: "Stale but filling."),
        new ItemDef("firewood", "Firewood", ItemCategory.Material, maxStack: 20),
        new ItemDef("rusty_sword", "Rusty sword", ItemCategory.Equipment, EquipSlot.MainHand,
            modifiers: new[] { new StatModifier(StatId.Damage, ModifierKind.Flat, 4) }),
        new ItemDef("iron_sword", "Iron sword", ItemCategory.Equipment, EquipSlot.MainHand,
            modifiers: new[]
            {
                new StatModifier(StatId.Damage, ModifierKind.Flat, 8),
                new StatModifier(StatId.MoveSpeed, ModifierKind.Flat, -0.05f),
            }),
        new ItemDef("gambeson", "Gambeson", ItemCategory.Equipment, EquipSlot.Body,
            modifiers: new[]
            {
                new StatModifier(StatId.Armor, ModifierKind.Flat, 8),
                new StatModifier(StatId.MaxHealth, ModifierKind.Flat, 20),
            }),
    });
}
