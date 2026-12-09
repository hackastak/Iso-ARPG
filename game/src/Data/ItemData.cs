using System.Linq;
using Game.Core.Items;
using Godot;

namespace Game.Data;

/// <summary>
/// An item type, as data. One .tres per item in resources/items/, and every item must also be listed in
/// resources/items/item_database.tres so save files (which store <see cref="Id"/>) can find it again.
/// </summary>
[GlobalClass]
public partial class ItemData : Resource
{
    /// <summary>Stable id stored in save files. Don't rename it once saves exist; lowercase_with_underscores.</summary>
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "Item";
    [Export(PropertyHint.MultilineText)] public string Description { get; set; } = "";
    [Export] public ItemCategory Category { get; set; } = ItemCategory.Material;
    /// <summary>Only used when Category is Equipment.</summary>
    [Export] public EquipSlot Slot { get; set; } = EquipSlot.None;
    /// <summary>How many fit in one inventory slot (equipment is always 1).</summary>
    [Export(PropertyHint.Range, "1,999,1")] public int MaxStack { get; set; } = 1;

    [ExportGroup("Effects")]
    /// <summary>Health restored on use (consumables).</summary>
    [Export(PropertyHint.Range, "0,1000,1,or_greater")] public float HealAmount { get; set; } = 0f;
    /// <summary>Hunger restored on use (consumables), on the same scale as <c>HungerData.MaxHunger</c> (100 by default).
    /// A food can heal, feed or both.</summary>
    [Export(PropertyHint.Range, "0,1000,1,or_greater")] public float HungerRestore { get; set; } = 0f;
    /// <summary>Stat changes while equipped.</summary>
    [Export] public Godot.Collections.Array<StatModifierData> Modifiers { get; set; } = new();

    [ExportGroup("Placing")]
    /// <summary>Crafting station id this item sets up in the world when used from the bag (e.g. "campfire" for a camp kit); empty =
    /// not placeable. Must match <c>CampData.StationId</c> today (the only placeable thing is the camp).</summary>
    [Export] public string PlacesStation { get; set; } = "";

    [ExportGroup("Placeholder look")]
    [Export] public Color IconColor { get; set; } = new(0.7f, 0.7f, 0.7f);
    /// <summary>Up to ~4 letters drawn on the slot icon. Empty = first three letters of the name.</summary>
    [Export] public string ShortName { get; set; } = "";

    public string Label => !string.IsNullOrWhiteSpace(ShortName)
        ? ShortName
        : (DisplayName.Length <= 3 ? DisplayName : DisplayName[..3]);

    /// <summary>The id, falling back to the resource file name when Id is empty.</summary>
    public string ResolvedId => !string.IsNullOrWhiteSpace(Id) ? Id.Trim() : ResourcePath.GetFile().GetBaseName();

    public ItemDef ToDef() => new(
        ResolvedId,
        DisplayName,
        Category,
        Slot,
        MaxStack,
        Modifiers.Where(m => m != null).Select(m => m.ToCore()),
        HealAmount,
        Description,
        HungerRestore,
        PlacesStation);
}
