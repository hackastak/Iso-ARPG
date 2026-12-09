using System;
using System.Collections.Generic;

namespace Game.Core.Crafting;

/// <summary>An item type and how many of it: one input or the output of a recipe.</summary>
public readonly record struct RecipeItem(string ItemId, int Count);

/// <summary>
/// Engine-free description of a crafting recipe. The Godot side builds these from <c>RecipeData</c> resources.
/// Inputs are consumed from the bag by item id; the output is added as a plain (unrolled, Common) item.
/// </summary>
public sealed class RecipeDef
{
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public IReadOnlyList<RecipeItem> Inputs { get; }
    public RecipeItem Output { get; }
    /// <summary>The station that must be nearby (e.g. "campfire"), or null/empty to craft anywhere.</summary>
    public string? StationId { get; }
    /// <summary>False hides the recipe until something unlocks it (nothing does yet; reserved for later).</summary>
    public bool Unlocked { get; }

    public bool NeedsStation => !string.IsNullOrEmpty(StationId);

    public RecipeDef(string id, string name, IEnumerable<RecipeItem> inputs, RecipeItem output, string? stationId = null,
        bool unlocked = true, string description = "")
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Recipe id must not be empty.", nameof(id));
        Id = id.Trim();
        Name = string.IsNullOrWhiteSpace(name) ? Id : name;
        Description = description ?? "";
        Inputs = inputs == null ? Array.Empty<RecipeItem>() : new List<RecipeItem>(inputs);
        Output = output;
        StationId = string.IsNullOrWhiteSpace(stationId) ? null : stationId.Trim();
        Unlocked = unlocked;
    }
}

/// <summary>Every known recipe, in display order, by id.</summary>
public sealed class RecipeBook
{
    private readonly List<RecipeDef> _recipes = new();
    private readonly Dictionary<string, RecipeDef> _byId = new(StringComparer.Ordinal);

    public IReadOnlyList<RecipeDef> All => _recipes;
    public int Count => _recipes.Count;

    public RecipeBook() { }
    public RecipeBook(IEnumerable<RecipeDef> recipes)
    {
        foreach (RecipeDef r in recipes) Add(r);
    }

    /// <summary>Adds a recipe. Throws if the id is already used.</summary>
    public void Add(RecipeDef recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        if (!_byId.TryAdd(recipe.Id, recipe)) throw new ArgumentException($"Duplicate recipe id '{recipe.Id}'.", nameof(recipe));
        _recipes.Add(recipe);
    }

    public bool TryGet(string id, out RecipeDef recipe) => _byId.TryGetValue(id ?? "", out recipe!);
}
