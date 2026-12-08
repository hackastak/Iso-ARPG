using System;
using System.Collections.Generic;
using Game.Core.Stats;

namespace Game.Core.Items;

/// <summary>
/// What is worn/wielded: at most one item instance per <see cref="EquipSlot"/>, stored as an <see cref="ItemStack"/>
/// of count 1 so its <see cref="ItemRoll"/> (rarity and affixes) comes along.
/// </summary>
public sealed class Equipment
{
    /// <summary>The <see cref="StatBlock"/> source name equipment modifiers are stored under.</summary>
    public const string StatSource = "equipment";

    private readonly Dictionary<EquipSlot, ItemStack> _items = new();

    public ItemCatalog Catalog { get; }

    /// <summary>Raised after anything is equipped or removed.</summary>
    public event Action? Changed;

    public Equipment(ItemCatalog catalog) => Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

    /// <summary>Equipped item ids by slot.</summary>
    public IReadOnlyDictionary<EquipSlot, string> Items
    {
        get
        {
            var ids = new Dictionary<EquipSlot, string>();
            foreach ((EquipSlot slot, ItemStack s) in _items) ids[slot] = s.ItemId;
            return ids;
        }
    }

    /// <summary>Equipped item instances (id + roll) by slot.</summary>
    public IReadOnlyDictionary<EquipSlot, ItemStack> Instances => _items;

    public string? Get(EquipSlot slot) => _items.TryGetValue(slot, out ItemStack s) ? s.ItemId : null;

    /// <summary>The instance in a slot (count 1, with its roll), or null.</summary>
    public ItemStack? GetStack(EquipSlot slot) => _items.TryGetValue(slot, out ItemStack s) ? s : null;

    /// <summary>
    /// Equips a plain equipment item in its own slot. Returns the id it replaced (null if the slot was empty).
    /// Throws if the item is not equipment.
    /// </summary>
    public string? Equip(string itemId) => Equip(new ItemStack(itemId, 1))?.ItemId;

    /// <summary>
    /// Equips an item instance (its roll included) in its own slot. Returns the instance it replaced (null if the slot
    /// was empty). Throws if the item is not equipment.
    /// </summary>
    public ItemStack? Equip(ItemStack item)
    {
        ItemDef def = Catalog.Get(item.ItemId);
        if (!def.IsEquipment) throw new InvalidOperationException($"'{item.ItemId}' is not equipment.");
        ItemStack? previous = GetStack(def.Slot);
        _items[def.Slot] = new ItemStack(def.Id, 1, item.Roll);
        Changed?.Invoke();
        return previous;
    }

    /// <summary>Removes and returns the id in a slot (null if empty).</summary>
    public string? Unequip(EquipSlot slot) => UnequipStack(slot)?.ItemId;

    /// <summary>Removes and returns the instance in a slot (null if empty).</summary>
    public ItemStack? UnequipStack(EquipSlot slot)
    {
        if (!_items.Remove(slot, out ItemStack s)) return null;
        Changed?.Invoke();
        return s;
    }

    public void Clear()
    {
        if (_items.Count == 0) return;
        _items.Clear();
        Changed?.Invoke();
    }

    /// <summary>Every modifier from every equipped item: each item's base modifiers, then its rolled affixes.</summary>
    public List<StatModifier> Modifiers()
    {
        var all = new List<StatModifier>();
        foreach (ItemStack s in _items.Values)
        {
            if (Catalog.TryGet(s.ItemId, out ItemDef def)) all.AddRange(def.Modifiers);
            if (s.Roll != null) all.AddRange(s.Roll.Modifiers());
        }
        return all;
    }

    /// <summary>Writes the current modifiers into <paramref name="stats"/> under <see cref="StatSource"/>.</summary>
    public void ApplyTo(StatBlock stats) => stats.SetSource(StatSource, Modifiers());
}
