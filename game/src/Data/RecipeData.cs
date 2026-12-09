using System.Linq;
using Game.Core.Crafting;
using Godot;

namespace Game.Data;

/// <summary>
/// A crafting recipe, as data (one .tres per recipe in resources/crafting/recipes/, listed in
/// resources/crafting/recipe_library.tres). Setting-agnostic: names and items are all data. See docs/crafting.md.
/// </summary>
[GlobalClass]
public partial class RecipeData : Resource
{
    /// <summary>Stable id (lowercase_with_underscores). Placeholder recipes are test_*.</summary>
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "Recipe";
    [Export(PropertyHint.MultilineText)] public string Description { get; set; } = "";
    /// <summary>Consumed from the bag, each by item id and count.</summary>
    [Export] public Godot.Collections.Array<RecipeIngredientData> Inputs { get; set; } = new();
    /// <summary>What a craft adds to the bag (a plain item: no rarity roll, so equipment comes out Common).</summary>
    [Export] public ItemData? Output { get; set; }
    [Export(PropertyHint.Range, "1,999,1")] public int OutputCount { get; set; } = 1;

    [ExportGroup("Rules")]
    /// <summary>The station that must be nearby (for example "campfire"; matches a CraftingStation's StationId). Empty = craft anywhere.</summary>
    [Export] public string StationId { get; set; } = "";
    /// <summary>Unticked recipes are hidden. Nothing unlocks them yet (reserved for later); the default is unlocked.</summary>
    [Export] public bool Unlocked { get; set; } = true;

    /// <summary>The id, falling back to the resource file name when Id is empty.</summary>
    public string ResolvedId => !string.IsNullOrWhiteSpace(Id) ? Id.Trim() : ResourcePath.GetFile().GetBaseName();

    public RecipeDef ToDef() => new(
        ResolvedId,
        DisplayName,
        Inputs.Where(i => i != null).Select(i => i.ToCore()),
        new RecipeItem(Output?.ResolvedId ?? "", OutputCount),
        string.IsNullOrWhiteSpace(StationId) ? null : StationId,
        Unlocked,
        Description);
}
