using System;
using System.Collections.Generic;
using Game.Core.Crafting;
using Game.Core.Items;
using Godot;

namespace Game.Data;

/// <summary>
/// The list of every crafting recipe (resources/crafting/recipe_library.tres), in the order the crafting panel shows
/// them. Add each new <see cref="RecipeData"/> here.
/// </summary>
[GlobalClass]
public partial class RecipeLibraryData : Resource
{
    public const string DefaultPath = "res://resources/crafting/recipe_library.tres";

    [Export] public Godot.Collections.Array<RecipeData> Recipes { get; set; } = new();

    private static RecipeLibraryData? _shared;
    private static bool _sharedLoaded;

    /// <summary>The game's recipes (loaded once from <see cref="DefaultPath"/>), or null if that file is missing.</summary>
    public static RecipeLibraryData? Shared
    {
        get
        {
            if (_sharedLoaded) return _shared;
            _sharedLoaded = true;
            _shared = ResourceLoader.Exists(DefaultPath) ? GD.Load<RecipeLibraryData>(DefaultPath) : null;
            if (_shared == null) GD.PushWarning($"RecipeLibraryData: {DefaultPath} is missing; there are no recipes.");
            return _shared;
        }
    }

    /// <summary>
    /// Builds the Core recipe book. A recipe with a problem (see <see cref="RecipeValidation"/>: unknown item, bad count,
    /// duplicate id) is reported and skipped, so one bad entry can't break the panel.
    /// </summary>
    public RecipeBook Build(ItemCatalog catalog)
    {
        var book = new RecipeBook();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (RecipeData? r in Recipes)
        {
            if (r == null) continue;
            try
            {
                RecipeDef def = r.ToDef();
                if (!seen.Add(def.Id))
                {
                    GD.PushWarning($"RecipeLibraryData: duplicate recipe id '{def.Id}' ({r.ResourcePath}) skipped.");
                    continue;
                }
                List<string> errors = RecipeValidation.Check(def, catalog);
                if (errors.Count > 0)
                {
                    foreach (string e in errors) GD.PushError($"RecipeLibraryData: {r.ResourcePath}: {e}");
                    continue;
                }
                book.Add(def);
            }
            catch (ArgumentException e)
            {
                GD.PushError($"RecipeLibraryData: {r.ResourcePath}: {e.Message}");
            }
        }
        return book;
    }
}
