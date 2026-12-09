namespace Game.Core.Items;

/// <summary>Operations that move items between an <see cref="Inventory"/> and <see cref="Equipment"/>. Rolls travel with the item.</summary>
public static class ItemActions
{
    /// <summary>
    /// Equips the item in inventory slot <paramref name="slot"/>. Whatever was equipped there before goes back into
    /// that same inventory slot (a straight swap, so it never fails for lack of room). False if not equipment.
    /// </summary>
    public static bool EquipFromInventory(Inventory inventory, int slot, Equipment equipment)
    {
        if (inventory[slot] is not { } stack || !inventory.Catalog.TryGet(stack.ItemId, out ItemDef def) || !def.IsEquipment)
            return false;
        inventory.TakeAt(slot, 1);
        ItemStack? previous = equipment.Equip(stack with { Count = 1 });
        if (previous is { } p) inventory.SetSlot(slot, p with { Count = 1 });
        return true;
    }

    /// <summary>Moves an equipped item into the first free inventory space. False if the slot is empty or there is no room.</summary>
    public static bool UnequipToInventory(Equipment equipment, EquipSlot slot, Inventory inventory)
    {
        if (equipment.GetStack(slot) is not { } item || inventory.RoomFor(item.ItemId, item.Roll) < 1) return false;
        equipment.UnequipStack(slot);
        inventory.Add(item.ItemId, 1, item.Roll);
        return true;
    }

    /// <summary>Uses up one placeable item (a camp kit) from a slot after it was set up. Returns its definition, or null if the slot
    /// holds nothing placeable.</summary>
    public static ItemDef? UsePlaceable(Inventory inventory, int slot)
    {
        if (inventory[slot] is not { } stack || !inventory.Catalog.TryGet(stack.ItemId, out ItemDef def) || !def.IsPlaceable)
            return null;
        inventory.TakeAt(slot, 1);
        return def;
    }

    /// <summary>Uses up one consumable from a slot. Returns its definition (for the heal amount), or null if not consumable.</summary>
    public static ItemDef? Consume(Inventory inventory, int slot)
    {
        if (inventory[slot] is not { } stack || !inventory.Catalog.TryGet(stack.ItemId, out ItemDef def) || !def.IsConsumable)
            return null;
        inventory.TakeAt(slot, 1);
        return def;
    }
}
