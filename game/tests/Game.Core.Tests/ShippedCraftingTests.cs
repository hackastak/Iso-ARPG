using System.IO;
using System.Text.RegularExpressions;
using Game.Core.Crafting;
using Game.Core.Items;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The shipped recipes (resources/crafting) and the crafting wiring, read from the .tres/.cs text without Godot.</summary>
public class ShippedCraftingTests
{
    private static ItemCatalog LoadCatalog()
    {
        Tres db = Tres.Read("resources/items/item_database.tres");
        var defs = new List<ItemDef>();
        foreach (string id in Tres.ExtIds(db.Main, "Items").Where(i => db.Ext[i].EndsWith(".tres")))
        {
            Tres item = Tres.Read(db.Ext[id]);
            var category = (ItemCategory)Tres.Int(item.Main, "Category", 0);
            var slot = (EquipSlot)Tres.Int(item.Main, "Slot", 0);
            defs.Add(new ItemDef(Tres.Str(item.Main, "Id"), Tres.Str(item.Main, "DisplayName"), category, slot, Tres.Int(item.Main, "MaxStack", 1)));
        }
        return new ItemCatalog(defs);
    }

    private static List<(RecipeDef Def, string Name)> LoadRecipes(ItemCatalog catalog)
    {
        Tres lib = Tres.Read("resources/crafting/recipe_library.tres");
        var list = new List<(RecipeDef, string)>();
        foreach (string extId in Tres.ExtIds(lib.Main, "Recipes").Where(i => lib.Ext[i].EndsWith(".tres")))
        {
            Tres r = Tres.Read(lib.Ext[extId]);
            var inputs = new List<RecipeItem>();
            foreach (string sub in Tres.SubIds(r.Main, "Inputs"))
            {
                string item = Tres.ExtIds(r.Subs[sub], "Item")[0];
                string itemId = Tres.Str(Tres.Read(r.Ext[item]).Main, "Id");
                inputs.Add(new RecipeItem(itemId, Tres.Int(r.Subs[sub], "Count", 1)));
            }
            string outId = Tres.Str(Tres.Read(r.Ext[Tres.ExtIds(r.Main, "Output")[0]]).Main, "Id");
            list.Add((new RecipeDef(Tres.Str(r.Main, "Id"), Tres.Str(r.Main, "DisplayName"), inputs,
                new RecipeItem(outId, Tres.Int(r.Main, "OutputCount", 1)), Tres.Str(r.Main, "StationId"),
                !r.Main.TryGetValue("Unlocked", out string? u) || u == "true"), extId));
        }
        return list;
    }

    [Fact]
    public void Library_ListsEveryRecipeFile_AndTheyAreValid()
    {
        ItemCatalog catalog = LoadCatalog();
        List<(RecipeDef Def, string Name)> recipes = LoadRecipes(catalog);
        string[] files = Directory.GetFiles(RepoFiles.GamePath("resources/crafting/recipes"), "*.tres");
        Assert.Equal(files.Length, recipes.Count);
        Assert.NotEmpty(recipes);
        Assert.Empty(RecipeValidation.Validate(recipes.Select(r => r.Def), catalog));
    }

    [Fact]
    public void StarterRecipes_AreClearlyTestData_AndUseFirewoodAndFlint()
    {
        ItemCatalog catalog = LoadCatalog();
        foreach ((RecipeDef def, _) in LoadRecipes(catalog))
        {
            Assert.StartsWith("test_", def.Id);
            Assert.EndsWith("(test)", def.Name);
            Assert.EndsWith("(test)", catalog.Get(def.Output.ItemId).Name);
            Assert.StartsWith("test_", def.Output.ItemId);
            Assert.True(def.Unlocked);
            Assert.All(def.Inputs, i => Assert.Contains(i.ItemId, new[] { "firewood", "flint" }));
            Assert.False(def.NeedsStation); // no station object ships yet, so the starter recipes work anywhere
        }
    }

    [Fact]
    public void StarterRecipes_IncludeATorchACampfireKitAndAnEquippableTool()
    {
        ItemCatalog catalog = LoadCatalog();
        var recipes = LoadRecipes(catalog).Select(r => r.Def).ToList();
        Assert.Contains(recipes, r => r.Output.ItemId == "test_torch");
        Assert.Contains(recipes, r => r.Output.ItemId == "test_campfire_kit");
        Assert.Contains(recipes, r => catalog.Get(r.Output.ItemId).IsEquipment);
    }

    [Fact]
    public void StarterRecipes_CanBeCraftedFromLootedMaterials_AndCraftedGearIsCommon()
    {
        ItemCatalog catalog = LoadCatalog();
        var recipes = LoadRecipes(catalog).Select(r => r.Def).ToList();
        var inv = new Inventory(24, catalog);
        inv.Add("firewood", 7);
        inv.Add("flint", 5);
        Assert.Equal(recipes.Count, CraftingRules.Available(recipes, inv, null).Count);
        foreach (RecipeDef r in recipes) Assert.Equal(CraftResult.Ok, CraftingRules.Craft(r, inv, null));
        Assert.All(Enumerable.Range(0, inv.Size).Select(i => inv[i]).Where(s => s != null), s => Assert.Null(s!.Value.Roll));
    }

    [Fact]
    public void CraftKey_IsC_AndNoOtherActionUsesIt()
    {
        string project = RepoFiles.Read("project.godot");
        Match crafting = Regex.Match(project, "\\ncrafting=\\{(.*?)\\n\\}", RegexOptions.Singleline);
        Assert.True(crafting.Success);
        Assert.Contains("\"physical_keycode\":67", crafting.Groups[1].Value); // C
        foreach (Match m in Regex.Matches(project, "\\n(\\w+)=\\{(.*?)\\n\\}", RegexOptions.Singleline))
            if (m.Groups[1].Value != "crafting")
                Assert.DoesNotContain("\"physical_keycode\":67,", m.Groups[2].Value);
        string setup = RepoFiles.Read("src/Nodes/InputSetup.cs");
        Assert.Contains("Crafting = \"crafting\"", setup);
        Assert.Contains("AddKey(Crafting, Key.C)", setup);
        Assert.DoesNotContain("Key.C)", setup.Replace("AddKey(Crafting, Key.C)", ""));
    }

    [Fact]
    public void TheHud_HasTheCraftingPanel_AndTheHintMentionsC()
    {
        string hud = RepoFiles.Read("src/Nodes/UI/Hud.cs");
        Assert.Contains("new CraftingPanel", hud);
        Assert.Contains("C crafting", hud);
        Assert.Contains("RecipeLibraryData.Shared", RepoFiles.Read("src/Nodes/UI/CraftingPanel.cs"));
        Assert.Contains("res://resources/crafting/recipe_library.tres", RepoFiles.Read("src/Data/RecipeLibraryData.cs"));
    }
}
