using System;
using System.Collections.Generic;
using Game.Core.Items;

namespace Game.Core.Crafting;

/// <summary>Why a craft can or cannot happen, in the order the checks run.</summary>
public enum CraftResult
{
    Ok = 0,
    /// <summary>The recipe is not unlocked.</summary>
    Locked,
    /// <summary>The recipe names an item the catalog doesn't know, has no inputs, or a count below 1 (bad data), or times &lt; 1.</summary>
    Invalid,
    /// <summary>The recipe needs a station and none of that id is nearby.</summary>
    MissingStation,
    /// <summary>The bag lacks some input (for the requested number of crafts).</summary>
    MissingInputs,
    /// <summary>Everything is there but the output would not fit in the bag (counting the slots the inputs free up).</summary>
    NoRoom,
}

/// <summary>One input of a recipe against the bag: how many are needed for one craft and how many the bag holds.</summary>
public readonly record struct IngredientStatus(string ItemId, int Need, int Have)
{
    public bool Enough => Have >= Need;
}

/// <summary>A recipe evaluated against a bag and the nearby stations (what the crafting panel shows).</summary>
public sealed record RecipeStatus(RecipeDef Recipe, CraftResult Result, int MaxCount, IReadOnlyList<IngredientStatus> Ingredients)
{
    public bool CanCraft => Result == CraftResult.Ok;
}

/// <summary>
/// The crafting rules, engine-free. A craft consumes the inputs by item id from the bag (any roll; last slots first,
/// like <see cref="Inventory.Remove"/>) and adds the output as a plain item with no roll (Common). It is all or nothing:
/// the change is tried on a copy of the bag first and only applied if the output fits, so a failed craft changes nothing
/// and a successful one raises the bag's Changed event once. <paramref name="stations"/> is the set of station ids the
/// player is near (null = none); see <see cref="StationProximity"/>.
/// </summary>
public static class CraftingRules
{
    /// <summary>Upper bound for "craft all" (keeps the room search cheap).</summary>
    public const int MaxBatch = 9999;

    /// <summary>Checks one or several crafts of the recipe against the bag and stations without changing anything.</summary>
    public static CraftResult Check(RecipeDef recipe, Inventory inventory, IReadOnlyCollection<string>? stations, int times = 1)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(inventory);
        if (!recipe.Unlocked) return CraftResult.Locked;
        if (times < 1 || !IsUsable(recipe, inventory.Catalog)) return CraftResult.Invalid;
        if (!StationOk(recipe, stations)) return CraftResult.MissingStation;
        foreach (RecipeItem i in recipe.Inputs)
            if (inventory.CountOf(i.ItemId) < (long)i.Count * times) return CraftResult.MissingInputs;
        return Simulate(recipe, inventory, times) == null ? CraftResult.NoRoom : CraftResult.Ok;
    }

    public static bool CanCraft(RecipeDef recipe, Inventory inventory, IReadOnlyCollection<string>? stations, int times = 1)
        => Check(recipe, inventory, stations, times) == CraftResult.Ok;

    /// <summary>Crafts the recipe <paramref name="times"/> times in one step. Returns Ok, or why not (the bag is then untouched).</summary>
    public static CraftResult Craft(RecipeDef recipe, Inventory inventory, IReadOnlyCollection<string>? stations, int times = 1)
    {
        CraftResult check = Check(recipe, inventory, stations, times);
        if (check != CraftResult.Ok) return check;
        Inventory? trial = Simulate(recipe, inventory, times);
        if (trial == null) return CraftResult.NoRoom; // cannot happen after a successful Check; kept so Craft is safe on its own
        inventory.CopySlotsFrom(trial);
        return CraftResult.Ok;
    }

    /// <summary>
    /// The most crafts that can be done in one go right now (0 if the recipe is locked, invalid, its station is missing
    /// or the first craft is impossible). Limited by the inputs held and by room for the output.
    /// </summary>
    public static int MaxCraftable(RecipeDef recipe, Inventory inventory, IReadOnlyCollection<string>? stations)
    {
        if (Check(recipe, inventory, stations, 1) == CraftResult.Ok)
        {
            long limit = MaxBatch;
            foreach (RecipeItem i in recipe.Inputs) limit = Math.Min(limit, inventory.CountOf(i.ItemId) / i.Count);
            for (int n = (int)limit; n >= 1; n--)
                if (Simulate(recipe, inventory, n) != null) return n;
        }
        return 0;
    }

    /// <summary>
    /// Every unlocked recipe in the given order with its status. Locked recipes are left out; recipes you cannot craft
    /// yet (missing inputs, station or room) are included, so a UI can grey them out.
    /// </summary>
    public static List<RecipeStatus> Evaluate(IEnumerable<RecipeDef> recipes, Inventory inventory, IReadOnlyCollection<string>? stations)
    {
        var list = new List<RecipeStatus>();
        foreach (RecipeDef r in recipes)
        {
            if (!r.Unlocked) continue;
            var ingredients = new List<IngredientStatus>();
            foreach (RecipeItem i in r.Inputs) ingredients.Add(new IngredientStatus(i.ItemId, i.Count, inventory.CountOf(i.ItemId)));
            list.Add(new RecipeStatus(r, Check(r, inventory, stations), MaxCraftable(r, inventory, stations), ingredients));
        }
        return list;
    }

    /// <summary>The recipes that can be crafted right now (unlocked, station near, inputs held, room for the output).</summary>
    public static List<RecipeDef> Available(IEnumerable<RecipeDef> recipes, Inventory inventory, IReadOnlyCollection<string>? stations)
    {
        var list = new List<RecipeDef>();
        foreach (RecipeDef r in recipes)
            if (CanCraft(r, inventory, stations)) list.Add(r);
        return list;
    }

    private static bool StationOk(RecipeDef recipe, IReadOnlyCollection<string>? stations)
    {
        if (!recipe.NeedsStation) return true;
        if (stations == null) return false;
        foreach (string s in stations)
            if (string.Equals(s, recipe.StationId, StringComparison.Ordinal)) return true;
        return false;
    }

    private static bool IsUsable(RecipeDef recipe, ItemCatalog catalog)
    {
        if (recipe.Inputs.Count == 0 || recipe.Output.Count < 1 || !catalog.Contains(recipe.Output.ItemId)) return false;
        foreach (RecipeItem i in recipe.Inputs)
            if (i.Count < 1 || !catalog.Contains(i.ItemId)) return false;
        return true;
    }

    /// <summary>The bag after <paramref name="times"/> crafts, or null if the output does not fit. The real bag is untouched.</summary>
    private static Inventory? Simulate(RecipeDef recipe, Inventory inventory, int times)
    {
        long outCount = (long)recipe.Output.Count * times;
        if (outCount > int.MaxValue) return null;
        Inventory trial = inventory.Clone();
        foreach (RecipeItem i in recipe.Inputs)
        {
            long need = (long)i.Count * times;
            if (need > int.MaxValue || trial.Remove(i.ItemId, (int)need) != need) return null;
        }
        return trial.Add(recipe.Output.ItemId, (int)outCount, null) == 0 ? trial : null;
    }
}
