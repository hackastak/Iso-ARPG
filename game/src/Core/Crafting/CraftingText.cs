using Game.Core.Items;

namespace Game.Core.Crafting;

/// <summary>Words for the crafting panel (engine-free so they can be tested).</summary>
public static class CraftingText
{
    /// <summary>A station id as a name: "stone_oven" becomes "Stone oven".</summary>
    public static string StationName(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "";
        string s = id.Trim().Replace('_', ' ');
        return char.ToUpperInvariant(s[0]) + s[1..];
    }

    /// <summary>"Firewood 1/2" (have/need).</summary>
    public static string Ingredient(string itemName, IngredientStatus status) => $"{itemName} {status.Have}/{status.Need}";

    /// <summary>"Torch (test)" or "Torch (test) x2".</summary>
    public static string Output(string itemName, int count) => count > 1 ? $"{itemName} x{count}" : itemName;

    /// <summary>Why a recipe can't be crafted, or "" when it can.</summary>
    public static string Reason(CraftResult result, RecipeDef recipe) => result switch
    {
        CraftResult.Ok => "",
        CraftResult.Locked => "Not unlocked yet",
        CraftResult.Invalid => "Recipe data is broken",
        CraftResult.MissingStation => $"Needs a nearby {CraftingText.StationName(recipe.StationId).ToLowerInvariant()}",
        CraftResult.MissingInputs => "Missing materials",
        CraftResult.NoRoom => "Bag is full",
        _ => "",
    };

    /// <summary>The HUD message after a craft: "Crafted Torch (test) x2".</summary>
    public static string Crafted(string itemName, int count) => $"Crafted {Output(itemName, count)}";
}
