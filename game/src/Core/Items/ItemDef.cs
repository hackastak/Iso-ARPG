using System;
using System.Collections.Generic;
using Game.Core.Stats;

namespace Game.Core.Items;

/// <summary>Broad item kind. Decides what "use" does.</summary>
public enum ItemCategory
{
    /// <summary>Crafting/survival material (wood, flint, hide). No use yet.</summary>
    Material = 0,
    /// <summary>Eaten/drunk: heals and/or restores hunger (more effects later).</summary>
    Consumable = 1,
    /// <summary>Worn or wielded in an <see cref="EquipSlot"/>; adds stat modifiers.</summary>
    Equipment = 2,
}

/// <summary>Equipment slots. Add new ones at the end (the numbers are stored in .tres files).</summary>
public enum EquipSlot
{
    None = 0,
    MainHand = 1,
    OffHand = 2,
    Head = 3,
    Body = 4,
    Hands = 5,
    Feet = 6,
}

/// <summary>
/// Engine-free description of an item type. The Godot side builds these from <c>ItemData</c> resources; the core
/// only ever refers to items by <see cref="Id"/> (which is what save files store).
/// </summary>
public sealed class ItemDef
{
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public ItemCategory Category { get; }
    /// <summary><see cref="EquipSlot.None"/> unless <see cref="Category"/> is Equipment.</summary>
    public EquipSlot Slot { get; }
    /// <summary>How many fit in one inventory slot. Equipment is always 1.</summary>
    public int MaxStack { get; }
    /// <summary>Health restored when a consumable is used.</summary>
    public float HealAmount { get; }
    /// <summary>Hunger restored when a consumable is used (0 = doesn't feed). See <c>Game.Core.Survival</c>.</summary>
    public float HungerRestore { get; }
    /// <summary>Stat changes while equipped.</summary>
    public IReadOnlyList<StatModifier> Modifiers { get; }
    /// <summary>The crafting station id using this item (right-click in the bag) sets up in the world, e.g. "campfire"; empty = it
    /// places nothing. See <c>Game.Core.Camp</c> and docs/camp.md.</summary>
    public string PlacesStation { get; }

    public bool IsEquipment => Category == ItemCategory.Equipment;
    public bool IsConsumable => Category == ItemCategory.Consumable;
    public bool IsPlaceable => PlacesStation.Length > 0;

    public ItemDef(
        string id,
        string name,
        ItemCategory category = ItemCategory.Material,
        EquipSlot slot = EquipSlot.None,
        int maxStack = 1,
        IEnumerable<StatModifier>? modifiers = null,
        float healAmount = 0f,
        string description = "",
        float hungerRestore = 0f,
        string placesStation = "")
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Item id must not be empty.", nameof(id));
        if (category == ItemCategory.Equipment && slot == EquipSlot.None)
            throw new ArgumentException($"Equipment item '{id}' needs an equip slot.", nameof(slot));
        Id = id.Trim();
        Name = string.IsNullOrWhiteSpace(name) ? Id : name;
        Description = description ?? "";
        Category = category;
        Slot = category == ItemCategory.Equipment ? slot : EquipSlot.None;
        MaxStack = category == ItemCategory.Equipment ? 1 : Math.Max(1, maxStack);
        HealAmount = MathF.Max(0f, healAmount);
        HungerRestore = float.IsFinite(hungerRestore) ? MathF.Max(0f, hungerRestore) : 0f;
        PlacesStation = (placesStation ?? "").Trim();
        Modifiers = modifiers == null ? Array.Empty<StatModifier>() : new List<StatModifier>(modifiers);
    }
}

/// <summary>Every known item type by id. Inventories, equipment, loot tables and saves resolve ids through this.</summary>
public sealed class ItemCatalog
{
    private readonly Dictionary<string, ItemDef> _items = new(StringComparer.Ordinal);

    public int Count => _items.Count;
    public IEnumerable<ItemDef> All => _items.Values;

    public ItemCatalog() { }
    public ItemCatalog(IEnumerable<ItemDef> items)
    {
        foreach (ItemDef d in items) Add(d);
    }

    /// <summary>Adds an item type. Throws if the id is already used.</summary>
    public void Add(ItemDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (!_items.TryAdd(def.Id, def)) throw new ArgumentException($"Duplicate item id '{def.Id}'.", nameof(def));
    }

    public bool Contains(string id) => id != null && _items.ContainsKey(id);
    public bool TryGet(string id, out ItemDef def) => _items.TryGetValue(id ?? "", out def!);

    public ItemDef Get(string id) => _items.TryGetValue(id ?? "", out ItemDef? d)
        ? d
        : throw new KeyNotFoundException($"Unknown item id '{id}'.");
}

/// <summary>
/// Some number of one item type. <see cref="Roll"/> is the instance's rarity and affixes (null = a plain item); stacks
/// only merge when both the id and the roll match (rolled items are equipment, which never stacks anyway).
/// </summary>
public readonly record struct ItemStack(string ItemId, int Count, ItemRoll? Roll = null);
