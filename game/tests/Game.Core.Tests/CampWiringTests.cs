using System.Text.RegularExpressions;
using Game.Core.Camp;
using Game.Core.Interaction;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The camp (GD-24) as shipped: input actions, the keys blocked during a conversation, camp.tres, the Player scene, the kit, the cooking recipes and the wiring in the level and the save node (read as text, no Godot).</summary>
public class CampWiringTests
{
    [Fact]
    public void EveryBlockedAction_IsARealInputAction_WithAKey()
    {
        string setup = RepoFiles.Read("src/Nodes/InputSetup.cs");
        string project = RepoFiles.Read("project.godot");
        foreach (string action in ConversationInput.BlockedActions)
        {
            Assert.Contains($"= \"{action}\";", setup);
            Assert.Matches($"\\n{action}=\\{{", project);
        }
    }

    [Fact]
    public void TheDialogueBox_SwallowsTheBlockedActions()
    {
        string panel = RepoFiles.Read("src/Nodes/UI/DialoguePanel.cs");
        Assert.Contains("ConversationInput.BlockedActions", panel);
        Assert.Contains("IsBlockedAction(@event)", panel);
        // F5 and F9 still pass through the box (saving itself is refused during a conversation, loading is allowed).
        Assert.DoesNotContain("QuickSave", panel);
        Assert.DoesNotContain("QuickLoad", panel);
    }

    [Fact]
    public void TheHungerDebugKeys_AreIgnoredDuringAConversation()
    {
        string hunger = RepoFiles.Read("src/Nodes/Survival/HungerController.cs");
        int input = hunger.IndexOf("public override void _UnhandledInput", StringComparison.Ordinal);
        int check = hunger.IndexOf("if (ConversationOpen()) return;", input, StringComparison.Ordinal);
        int f6 = hunger.IndexOf("Key.F6", input, StringComparison.Ordinal);
        Assert.True(input > 0 && check > input && f6 > check, "the conversation check must come before the F6/F7 handling");
        Assert.Contains("DialogueController { IsOpen: true }", hunger);
    }

    [Fact]
    public void TheCampKeys_AreIgnoredDuringAConversation()
    {
        string camp = RepoFiles.Read("src/Nodes/Camp/CampController.cs");
        Assert.Contains("if (!@event.IsActionPressed(InputSetup.Rest) || ConversationOpen()) return;", camp);
        Assert.Contains("CampRules.CheckPlace(player.IsDead, level.IsTravelling, ConversationOpen())", camp);
        Assert.Contains("if (ConversationOpen()) return false;", camp); // TryRest, however it is called
    }

    [Fact]
    public void RestKey_IsH_AndNoOtherActionUsesIt()
    {
        string project = RepoFiles.Read("project.godot");
        Match rest = Regex.Match(project, "\\nrest=\\{(.*?)\\n\\}", RegexOptions.Singleline);
        Assert.True(rest.Success);
        Assert.Contains("\"physical_keycode\":72,", rest.Groups[1].Value); // H
        foreach (Match m in Regex.Matches(project, "\\n(\\w+)=\\{(.*?)\\n\\}", RegexOptions.Singleline))
            if (m.Groups[1].Value != "rest")
                Assert.DoesNotContain("\"physical_keycode\":72,", m.Groups[2].Value);
        string setup = RepoFiles.Read("src/Nodes/InputSetup.cs");
        Assert.Contains("Rest = \"rest\"", setup);
        Assert.Contains("AddKey(Rest, Key.H)", setup);
        Assert.Contains("rest at camp", RepoFiles.Read("src/Nodes/UI/Hud.cs")); // the hint shows the live key (K(\"rest\"))
        Assert.Contains("K(\"rest\")", RepoFiles.Read("src/Nodes/UI/Hud.cs"));
    }

    // --- the shipped data and wiring ---------------------------------------------------------------------------

    [Fact]
    public void CampData_ShipsSensibleNumbers_AndTheCampfirePicture()
    {
        Tres camp = Tres.Read("resources/survival/camp.tres");
        Assert.Equal("campfire", Tres.Str(camp.Main, "StationId"));
        Assert.EndsWith("campfire.tres", camp.Ext[Tres.ExtIds(camp.Main, "Prop")[0]]);
        float F(string key, float fallback) => camp.Main.TryGetValue(key, out string? v) ? float.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : fallback;
        var settings = new CampSettings(Tres.Str(camp.Main, "StationId"), F("StationRadius", 96f), F("RestHealFraction", 1f),
            F("RestHungerCost", 15f), F("RestCooldownSeconds", 30f), (int)F("MaxCamps", 1));
        Assert.Equal(96f, settings.StationRadius); // the same radius a CraftingStation has by default
        Assert.Equal(1, settings.MaxCamps);
        Assert.Contains("Radius { get; set; } = 96f", RepoFiles.Read("src/Nodes/Crafting/CraftingStation.cs"));
        Assert.Contains("res://resources/survival/camp.tres", RepoFiles.Read("src/Data/CampData.cs"));
    }

    [Fact]
    public void ThePlayerScene_HasTheCampNode()
    {
        string player = RepoFiles.Read("scenes/player/Player.tscn");
        Assert.Contains("[node name=\"Camp\" type=\"Node\" parent=\".\"]", player);
        Assert.Contains("res://src/Nodes/Camp/CampController.cs", player);
        Assert.Contains("res://resources/survival/camp.tres", player);
        Assert.Contains("GetNodeOrNull<Camp.CampController>(\"Camp\")", RepoFiles.Read("src/Nodes/Player.cs"));
    }

    [Fact]
    public void TheKit_PlacesTheCampStation_AndNothingElseDoes()
    {
        Tres kit = Tres.Read("resources/items/test_campfire_kit.tres");
        Assert.Equal("campfire", Tres.Str(kit.Main, "PlacesStation"));
        foreach (string file in Directory.GetFiles(RepoFiles.GamePath("resources/items"), "*.tres"))
            if (Path.GetFileName(file) != "test_campfire_kit.tres")
                Assert.DoesNotContain("PlacesStation", File.ReadAllText(file));
    }

    [Fact]
    public void Cooking_NeedsTheCampfire_AndIsClearlyTestData()
    {
        Tres lib = Tres.Read("resources/crafting/recipe_library.tres");
        var cooked = new List<Tres>();
        foreach (string id in Tres.ExtIds(lib.Main, "Recipes").Where(i => lib.Ext[i].EndsWith(".tres")))
        {
            Tres r = Tres.Read(lib.Ext[id]);
            if (Tres.Str(r.Main, "StationId") == "campfire") cooked.Add(r);
        }
        Assert.True(cooked.Count >= 2);
        foreach (Tres r in cooked)
        {
            Assert.StartsWith("test_", Tres.Str(r.Main, "Id"));
            Assert.EndsWith("(test)", Tres.Str(r.Main, "DisplayName"));
        }
        // Both use the new Raw meat (test); one makes the existing Dried meat, one a new Roast meat (test).
        Assert.Contains(cooked, r => r.Ext[Tres.ExtIds(r.Main, "Output")[0]].EndsWith("dried_meat.tres"));
        Assert.Contains(cooked, r => r.Ext[Tres.ExtIds(r.Main, "Output")[0]].EndsWith("test_roast_meat.tres"));
    }

    [Fact]
    public void TheNewFoodItems_AreTestData_AreInTheDatabase_AndRoastMeatFeeds()
    {
        string db = RepoFiles.Read("resources/items/item_database.tres");
        Assert.Contains("test_raw_meat.tres", db);
        Assert.Contains("test_roast_meat.tres", db);
        Tres raw = Tres.Read("resources/items/test_raw_meat.tres");
        Assert.Equal("test_raw_meat", Tres.Str(raw.Main, "Id"));
        Assert.EndsWith("(test)", Tres.Str(raw.Main, "DisplayName"));
        Assert.Equal(0, Tres.Int(raw.Main, "Category", 0)); // a material: it can't be eaten raw
        Tres roast = Tres.Read("resources/items/test_roast_meat.tres");
        Assert.EndsWith("(test)", Tres.Str(roast.Main, "DisplayName"));
        Assert.Equal(1, Tres.Int(roast.Main, "Category", 0)); // consumable
        Assert.Contains("HungerRestore = 40.0", RepoFiles.Read("resources/items/test_roast_meat.tres"));
        Assert.Contains("HealAmount = 25.0", RepoFiles.Read("resources/items/test_roast_meat.tres"));
    }

    [Fact]
    public void RawMeat_CanBeFound_InChestsAndFromBandits()
    {
        Assert.Contains("test_raw_meat.tres", RepoFiles.Read("resources/loot/chest_supplies.tres"));
        Assert.Contains("test_raw_meat.tres", RepoFiles.Read("resources/loot/bandit_loot.tres"));
    }

    [Fact]
    public void TheLevel_SpawnsAndPlacesCamps_ThroughTheRunState()
    {
        string level = RepoFiles.Read("src/Nodes/LevelBuilder.cs");
        Assert.Contains("public bool PlaceCamp(Vector2 world, CampData data)", level);
        Assert.Contains("SpawnCamps(areaId, group);", level); // every area spawn brings its camps back (loads, swaps, joins)
        string save = RepoFiles.Read("src/Nodes/SaveGame.cs");
        Assert.Contains("data.Camps = Level.State.CampsToSave();", save);
        Assert.Contains("WorldState.FromSave(data.Area, data.World, data.Objects, data.Camps)", save);
        Assert.Contains("PlacesStation", RepoFiles.Read("src/Nodes/Items/PlayerInventory.cs"));
    }
}
