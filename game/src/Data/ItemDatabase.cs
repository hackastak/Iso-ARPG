using System;
using System.Collections.Generic;
using Game.Core.Items;
using Godot;

namespace Game.Data;

/// <summary>
/// The list of every item in the game (resources/items/item_database.tres). Saves store item ids; this is how they
/// are turned back into items. Add each new ItemData here.
/// </summary>
[GlobalClass]
public partial class ItemDatabase : Resource
{
    [Export] public Godot.Collections.Array<ItemData> Items { get; set; } = new();

    /// <summary>Builds the Core catalog and an id -> resource lookup. Bad or duplicate entries are reported and skipped.</summary>
    public (ItemCatalog Catalog, Dictionary<string, ItemData> ById) Build()
    {
        var catalog = new ItemCatalog();
        var byId = new Dictionary<string, ItemData>(StringComparer.Ordinal);
        foreach (ItemData? item in Items)
        {
            if (item == null) continue;
            try
            {
                ItemDef def = item.ToDef();
                if (byId.ContainsKey(def.Id))
                {
                    GD.PushWarning($"ItemDatabase: duplicate item id '{def.Id}' ({item.ResourcePath}) skipped.");
                    continue;
                }
                catalog.Add(def);
                byId[def.Id] = item;
            }
            catch (ArgumentException e)
            {
                GD.PushError($"ItemDatabase: {item.ResourcePath}: {e.Message}");
            }
        }
        return (catalog, byId);
    }
}
