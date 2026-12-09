using System;
using System.Collections.Generic;
using Game.Core.Items;

namespace Game.Core.Crafting;

/// <summary>Data checks for recipes (used by the tests and, when the game starts, logged by the recipe library).</summary>
public static class RecipeValidation
{
    /// <summary>Problems with one recipe against the item catalog (empty = fine).</summary>
    public static List<string> Check(RecipeDef r, ItemCatalog catalog)
    {
        var errors = new List<string>();
        string w = $"recipe {r.Id}";
        if (string.IsNullOrWhiteSpace(r.Name)) errors.Add($"{w}: no name.");
        if (r.Inputs.Count == 0) errors.Add($"{w}: no inputs.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (RecipeItem i in r.Inputs)
        {
            if (string.IsNullOrWhiteSpace(i.ItemId)) { errors.Add($"{w}: an input has no item."); continue; }
            if (!catalog.Contains(i.ItemId)) errors.Add($"{w}: input item '{i.ItemId}' doesn't exist.");
            if (i.Count < 1) errors.Add($"{w}: input '{i.ItemId}' count {i.Count} must be at least 1.");
            if (!seen.Add(i.ItemId)) errors.Add($"{w}: input '{i.ItemId}' is listed twice (use one entry with a bigger count).");
        }
        if (string.IsNullOrWhiteSpace(r.Output.ItemId)) errors.Add($"{w}: no output item.");
        else if (!catalog.Contains(r.Output.ItemId)) errors.Add($"{w}: output item '{r.Output.ItemId}' doesn't exist.");
        if (r.Output.Count < 1) errors.Add($"{w}: output count {r.Output.Count} must be at least 1.");
        if (r.StationId != null && r.StationId.Contains(' ')) errors.Add($"{w}: station id '{r.StationId}' must not contain spaces.");
        return errors;
    }

    /// <summary>Problems with a list of recipes: duplicate ids plus each recipe's own (see <see cref="Check"/>).</summary>
    public static List<string> Validate(IEnumerable<RecipeDef> recipes, ItemCatalog catalog)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (RecipeDef r in recipes)
        {
            if (!ids.Add(r.Id)) errors.Add($"Duplicate recipe id '{r.Id}'.");
            errors.AddRange(Check(r, catalog));
        }
        return errors;
    }
}
