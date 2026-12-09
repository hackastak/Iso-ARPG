using Game.Core.Crafting;
using Godot;

namespace Game.Data;

/// <summary>An item and a count: one input of a <see cref="RecipeData"/> (a sub-resource).</summary>
[GlobalClass]
public partial class RecipeIngredientData : Resource
{
    /// <summary>Must be listed in resources/items/item_database.tres.</summary>
    [Export] public ItemData? Item { get; set; }
    [Export(PropertyHint.Range, "1,999,1")] public int Count { get; set; } = 1;

    public RecipeItem ToCore() => new(Item?.ResolvedId ?? "", Count);
}
