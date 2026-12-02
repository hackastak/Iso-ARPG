using Game.Core.Items;
using Game.Core.Stats;
using Xunit;

namespace Game.Core.Tests;

public class ItemDefTests
{
    [Fact]
    public void Equipment_IsNeverStackable_AndNeedsASlot()
    {
        var d = new ItemDef("cap", "Cap", ItemCategory.Equipment, EquipSlot.Head, maxStack: 5);
        Assert.Equal(1, d.MaxStack);
        Assert.Throws<ArgumentException>(() => new ItemDef("x", "X", ItemCategory.Equipment));
        Assert.Throws<ArgumentException>(() => new ItemDef(" ", "X"));
    }

    [Fact]
    public void NonEquipment_HasNoSlot()
        => Assert.Equal(EquipSlot.None, new ItemDef("wood", "Wood", ItemCategory.Material, EquipSlot.Head).Slot);

    [Fact]
    public void Catalog_RejectsDuplicateIds()
    {
        ItemCatalog c = TestItems.Catalog();
        Assert.Throws<ArgumentException>(() => c.Add(new ItemDef("bread", "Other bread")));
        Assert.Throws<KeyNotFoundException>(() => c.Get("nope"));
    }

    [Fact]
    public void ItemText_ListsKindEffectsAndDescription()
    {
        ItemCatalog c = TestItems.Catalog();
        Assert.Equal(new[] { "Iron sword", "Equipment (Main hand)", "+8 Damage", "-5% Move speed" }, ItemText.Lines(c.Get("iron_sword")));
        Assert.Equal(new[] { "Bread x3", "Consumable", "Restores 20 health", "Stacks to 10", "Stale but filling." },
            ItemText.Lines(c.Get("bread"), 3));
    }
}

public class InventoryTests
{
    [Fact]
    public void Add_TopsUpStacksThenFillsEmptySlots_ReturnsLeftover()
    {
        var inv = new Inventory(3, TestItems.Catalog());
        Assert.Equal(0, inv.Add("bread", 4));
        Assert.Equal(0, inv.Add("bread", 8));          // 10 in slot 0, 2 in slot 1
        Assert.Equal(new ItemStack("bread", 10), inv[0]);
        Assert.Equal(new ItemStack("bread", 2), inv[1]);
        Assert.Equal(5, inv.Add("bread", 23));          // 8 more in slot 1, 10 in slot 2, 5 left over
        Assert.Equal(30, inv.CountOf("bread"));
        Assert.Equal(0, inv.RoomFor("bread"));
        Assert.Equal(-1, inv.FirstEmpty());
    }

    [Fact]
    public void Add_UnknownItemThrows_AndZeroIsNoop()
    {
        var inv = new Inventory(2, TestItems.Catalog());
        int changes = 0;
        inv.Changed += () => changes++;
        Assert.Equal(0, inv.Add("bread", 0));
        Assert.Equal(0, changes);
        Assert.Throws<KeyNotFoundException>(() => inv.Add("ghost", 1));
    }

    [Fact]
    public void Equipment_TakesOneSlotEach()
    {
        var inv = new Inventory(2, TestItems.Catalog());
        Assert.Equal(1, inv.Add("rusty_sword", 3));
        Assert.Equal(new ItemStack("rusty_sword", 1), inv[1]);
    }

    [Fact]
    public void TakeAt_AndRemove()
    {
        var inv = new Inventory(4, TestItems.Catalog());
        inv.Add("firewood", 25); // 20 + 5
        Assert.Equal(new ItemStack("firewood", 3), inv.TakeAt(1, 3));
        Assert.Equal(new ItemStack("firewood", 2), inv[1]);
        Assert.Equal(new ItemStack("firewood", 2), inv.TakeAt(1));
        Assert.Null(inv[1]);
        Assert.Null(inv.TakeAt(1));
        Assert.Equal(20, inv.Remove("firewood", 50));
        Assert.Equal(0, inv.CountOf("firewood"));
    }

    [Fact]
    public void Move_ToEmpty_Merge_Swap()
    {
        var inv = new Inventory(4, TestItems.Catalog());
        inv.SetSlot(0, new ItemStack("bread", 7));
        inv.SetSlot(1, new ItemStack("bread", 6));
        inv.SetSlot(2, new ItemStack("firewood", 1));

        Assert.True(inv.Move(1, 0));                 // merge: 10 in 0, 3 left in 1
        Assert.Equal(new ItemStack("bread", 10), inv[0]);
        Assert.Equal(new ItemStack("bread", 3), inv[1]);

        Assert.True(inv.Move(2, 1));                 // swap different items
        Assert.Equal(new ItemStack("firewood", 1), inv[1]);
        Assert.Equal(new ItemStack("bread", 3), inv[2]);

        Assert.True(inv.Move(1, 3));                 // move to empty
        Assert.Null(inv[1]);
        Assert.Equal(new ItemStack("firewood", 1), inv[3]);

        Assert.False(inv.Move(1, 2));                // from empty
        Assert.False(inv.Move(2, 2));
        Assert.False(inv.Move(0, 99));
    }

    [Fact]
    public void SetSlot_ValidatesCount()
    {
        var inv = new Inventory(2, TestItems.Catalog());
        Assert.Throws<ArgumentOutOfRangeException>(() => inv.SetSlot(0, new ItemStack("bread", 11)));
        Assert.Throws<ArgumentOutOfRangeException>(() => inv.SetSlot(0, new ItemStack("bread", 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => inv.SetSlot(5, null));
    }
}

public class EquipmentTests
{
    [Fact]
    public void Equip_ReturnsPrevious_AndRejectsNonEquipment()
    {
        var eq = new Equipment(TestItems.Catalog());
        Assert.Null(eq.Equip("rusty_sword"));
        Assert.Equal("rusty_sword", eq.Equip("iron_sword"));
        Assert.Equal("iron_sword", eq.Get(EquipSlot.MainHand));
        Assert.Throws<InvalidOperationException>(() => eq.Equip("bread"));
        Assert.Equal("iron_sword", eq.Unequip(EquipSlot.MainHand));
        Assert.Null(eq.Unequip(EquipSlot.MainHand));
    }

    [Fact]
    public void ApplyTo_PutsAllModifiersIntoStats()
    {
        var eq = new Equipment(TestItems.Catalog());
        var stats = new StatBlock();
        stats.SetBase(StatId.MaxHealth, 100);
        stats.SetBase(StatId.MoveSpeed, 1);
        eq.Equip("iron_sword");
        eq.Equip("gambeson");
        eq.ApplyTo(stats);
        Assert.Equal(8, stats.Get(StatId.Damage), 3);
        Assert.Equal(8, stats.Get(StatId.Armor), 3);
        Assert.Equal(120, stats.Get(StatId.MaxHealth), 3);
        Assert.Equal(0.95f, stats.Get(StatId.MoveSpeed), 3);
        eq.Clear();
        eq.ApplyTo(stats);
        Assert.Equal(0, stats.Get(StatId.Damage), 3);
    }

    [Fact]
    public void EquipFromInventory_SwapsOldItemIntoSameSlot()
    {
        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(3, c);
        var eq = new Equipment(c);
        inv.SetSlot(2, new ItemStack("rusty_sword", 1));
        Assert.True(ItemActions.EquipFromInventory(inv, 2, eq));
        Assert.Null(inv[2]);
        inv.SetSlot(1, new ItemStack("iron_sword", 1));
        Assert.True(ItemActions.EquipFromInventory(inv, 1, eq));
        Assert.Equal("iron_sword", eq.Get(EquipSlot.MainHand));
        Assert.Equal(new ItemStack("rusty_sword", 1), inv[1]);
        inv.SetSlot(0, new ItemStack("bread", 2));
        Assert.False(ItemActions.EquipFromInventory(inv, 0, eq));
        Assert.False(ItemActions.EquipFromInventory(inv, 2, eq)); // empty
    }

    [Fact]
    public void UnequipToInventory_NeedsRoom()
    {
        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(1, c);
        var eq = new Equipment(c);
        eq.Equip("gambeson");
        inv.Add("firewood", 1);
        Assert.False(ItemActions.UnequipToInventory(eq, EquipSlot.Body, inv));
        Assert.Equal("gambeson", eq.Get(EquipSlot.Body));
        inv.Clear();
        Assert.True(ItemActions.UnequipToInventory(eq, EquipSlot.Body, inv));
        Assert.Null(eq.Get(EquipSlot.Body));
        Assert.Equal(new ItemStack("gambeson", 1), inv[0]);
        Assert.False(ItemActions.UnequipToInventory(eq, EquipSlot.Head, inv));
    }

    [Fact]
    public void Consume_UsesOneConsumable()
    {
        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(2, c);
        inv.Add("bread", 2);
        inv.Add("firewood", 1);
        Assert.Equal(20, ItemActions.Consume(inv, 0)!.HealAmount);
        Assert.Equal(new ItemStack("bread", 1), inv[0]);
        Assert.Null(ItemActions.Consume(inv, 1));
        Assert.Equal(1, inv.CountOf("firewood"));
    }
}
