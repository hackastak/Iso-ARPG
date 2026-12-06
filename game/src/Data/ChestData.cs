using System.Collections.Generic;
using System.Linq;
using Game.Core.Items;
using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>
/// An openable chest: a stable id (unique; saves use area id + this id), a loot table and/or fixed items (existing item
/// ids), optional closed/open sprites (Gridwright chest_closed / chest_open by default), and an optional required item
/// reserved for a key later (unused: opening does not check it). Placed in an area via <see cref="ChestPlacementData"/>.
/// See docs/chests.md.
/// </summary>
[GlobalClass]
public partial class ChestData : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "Chest";
    /// <summary>Rolled when the chest is opened (in addition to <see cref="Items"/>).</summary>
    [Export] public LootTableData? Loot { get; set; }
    /// <summary>Always granted on open (in addition to a loot-table roll).</summary>
    [Export] public Godot.Collections.Array<ItemData> Items { get; set; } = new();
    /// <summary>Reserved: a key or similar. Not checked when opening.</summary>
    [Export] public ItemData? RequiredItem { get; set; }

    [ExportGroup("Look")]
    [Export] public Texture2D? ClosedSprite { get; set; }
    [Export] public Texture2D? OpenSprite { get; set; }
    [Export] public Texture2D? ClosedShadow { get; set; }
    [Export] public Texture2D? OpenShadow { get; set; }
    /// <summary>Gridwright anchor of the 2x sprite (pixel on the back corner of the cell); default matches the pack's chest.</summary>
    [Export] public Vector2 Anchor { get; set; } = new(32, 32);
    [Export] public Vector2 ShadowAnchor { get; set; } = new(32, 32);
    [Export(PropertyHint.Range, "0,1,0.01")] public float ShadowOpacity { get; set; } = 0.35f;
    /// <summary>Ground distance (px) within which "[E] Open ..." shows and E opens the chest.</summary>
    [Export(PropertyHint.Range, "16,200,1")] public float OpenRange { get; set; } = 56f;

    public ChestDef ToCore()
    {
        var fixedItems = new List<ItemStack>();
        var counts = new Dictionary<string, int>(System.StringComparer.Ordinal);
        foreach (ItemData? d in Items)
        {
            if (d == null) continue;
            string id = d.ResolvedId;
            counts[id] = counts.GetValueOrDefault(id) + 1;
        }
        foreach ((string id, int n) in counts) fixedItems.Add(new ItemStack(id, n));
        LootTable? table = null;
        if (Loot != null) table = Loot.Build().Table;
        string? key = RequiredItem?.ResolvedId;
        return new ChestDef(Id.Trim(), string.IsNullOrWhiteSpace(DisplayName) ? "Chest" : DisplayName, fixedItems, table,
            string.IsNullOrEmpty(key) ? null : key);
    }
}
