using System;
using System.Collections.Generic;
using Game.Core.Stats;

namespace Game.Core.Items;

/// <summary>What is worn/wielded: at most one item per <see cref="EquipSlot"/>, by id.</summary>
public sealed class Equipment
{
    /// <summary>The <see cref="StatBlock"/> source name equipment modifiers are stored under.</summary>
    public const string StatSource = "equipment";

    private readonly Dictionary<EquipSlot, string> _items = new();

    public ItemCatalog Catalog { get; }

    /// <summary>Raised after anything is equipped or removed.</summary>
    public event Action? Changed;

    public Equipment(ItemCatalog catalog) => Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

    public IReadOnlyDictionary<EquipSlot, string> Items => _items;

    public string? Get(EquipSlot slot) => _items.TryGetValue(slot, out string? id) ? id : null;

    /// <summary>
    /// Equips an equipment item in its own slot. Returns the id it replaced (null if the slot was empty).
    /// Throws if the item is not equipment.
    /// </summary>
    public string? Equip(string itemId)
    {
        ItemDef def = Catalog.Get(itemId);
        if (!def.IsEquipment) throw new InvalidOperationException($"'{itemId}' is not equipment.");
        string? previous = Get(def.Slot);
        _items[def.Slot] = def.Id;
        Changed?.Invoke();
        return previous;
    }

    /// <summary>Removes and returns the item in a slot (null if empty).</summary>
    public string? Unequip(EquipSlot slot)
    {
        if (!_items.Remove(slot, out string? id)) return null;
        Changed?.Invoke();
        return id;
    }

    public void Clear()
    {
        if (_items.Count == 0) return;
        _items.Clear();
        Changed?.Invoke();
    }

    /// <summary>Every modifier from every equipped item.</summary>
    public List<StatModifier> Modifiers()
    {
        var all = new List<StatModifier>();
        foreach (string id in _items.Values)
            if (Catalog.TryGet(id, out ItemDef def)) all.AddRange(def.Modifiers);
        return all;
    }

    /// <summary>Writes the current modifiers into <paramref name="stats"/> under <see cref="StatSource"/>.</summary>
    public void ApplyTo(StatBlock stats) => stats.SetSource(StatSource, Modifiers());
}
