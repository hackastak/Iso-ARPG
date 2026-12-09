using System.Text.RegularExpressions;
using Game.Core.Camp;
using Game.Core.Events;
using Game.Core.Interaction;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.World;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The camp (GD-24), engine-free part: placing and resting rules, camps in the run state, save v9 and the migration, events, and the conversation input block list. The shipped data and wiring are in <see cref="CampWiringTests"/>.</summary>
public class CampTests
{
    private static CampSettings Settings(float heal = 1f, float cost = 15f, float cooldown = 30f, int max = 1)
        => new("campfire", 96f, heal, cost, cooldown, max);

    // --- settings --------------------------------------------------------------------------------------------

    [Fact]
    public void Defaults_AreACampfireThatMovesAndHealsFully()
    {
        var s = new CampSettings();
        Assert.Equal("campfire", s.StationId);
        Assert.Equal(96f, s.StationRadius);
        Assert.Equal(1f, s.RestHealFraction);
        Assert.Equal(1, s.MaxCamps);
    }

    [Theory]
    [InlineData("", 96f, 1f, 15f, 30f, 1)]
    [InlineData("camp fire", 96f, 1f, 15f, 30f, 1)]
    [InlineData("campfire", 0f, 1f, 15f, 30f, 1)]
    [InlineData("campfire", 96f, 1.5f, 15f, 30f, 1)]
    [InlineData("campfire", 96f, -0.1f, 15f, 30f, 1)]
    [InlineData("campfire", 96f, 1f, -1f, 30f, 1)]
    [InlineData("campfire", 96f, 1f, 15f, -1f, 1)]
    [InlineData("campfire", 96f, 1f, 15f, 30f, 0)]
    public void BadSettings_AreRejected(string id, float radius, float heal, float cost, float cooldown, int max)
        => Assert.ThrowsAny<ArgumentException>(() => new CampSettings(id, radius, heal, cost, cooldown, max));

    // --- resting ---------------------------------------------------------------------------------------------

    [Fact]
    public void Rest_FarFromACamp_DoesNothing()
    {
        RestResult r = CampRules.Rest(Settings(), nearCamp: false, health: 10, maxHealth: 100, hunger: 80, cooldownLeft: 0);
        Assert.Equal(RestKind.NotNearCamp, r.Kind);
        Assert.False(r.Saves);
        Assert.Equal(0f, r.Heal);
    }

    [Fact]
    public void Rest_HealsEverythingByDefault_AndSpendsHunger()
    {
        RestResult r = CampRules.Rest(Settings(), true, 40, 100, 80, 0);
        Assert.Equal(RestKind.Rested, r.Kind);
        Assert.True(r.Saves);
        Assert.Equal(60f, r.Heal);
        Assert.Equal(15f, r.HungerCost);
        Assert.True(r.StartCooldown);
    }

    [Fact]
    public void Rest_HealsOnlyTheConfiguredFraction_NeverPastFull()
    {
        Assert.Equal(25f, CampRules.Rest(Settings(heal: 0.25f), true, 10, 100, 80, 0).Heal);
        Assert.Equal(5f, CampRules.Rest(Settings(heal: 0.25f), true, 95, 100, 80, 0).Heal);
        Assert.Equal(5f, CampRules.Rest(Settings(), true, 95, 100, 80, 0).Heal);
    }

    [Fact]
    public void Rest_NeverSpendsMoreHungerThanYouHave()
    {
        RestResult r = CampRules.Rest(Settings(cost: 15), true, 10, 100, hunger: 6, 0);
        Assert.Equal(RestKind.Rested, r.Kind);
        Assert.Equal(6f, r.HungerCost);
        Assert.Equal(0f, CampRules.Rest(Settings(cost: 15), true, 10, 100, hunger: 0, 0).HungerCost);
        Assert.Equal(RestKind.Rested, CampRules.Rest(Settings(cost: 15), true, 10, 100, hunger: 0, 0).Kind); // resting can't starve you
    }

    [Fact]
    public void Rest_AtFullHealth_OnlySaves_AndCostsNothing()
    {
        RestResult r = CampRules.Rest(Settings(), true, 100, 100, 80, 0);
        Assert.Equal(RestKind.SavedOnly, r.Kind);
        Assert.True(r.Saves);
        Assert.Equal(0f, r.Heal);
        Assert.Equal(0f, r.HungerCost);
        Assert.False(r.StartCooldown);
    }

    [Fact]
    public void Rest_DuringTheCooldown_OnlySaves()
    {
        RestResult r = CampRules.Rest(Settings(), true, 10, 100, 80, cooldownLeft: 12.5f);
        Assert.Equal(RestKind.SavedOnly, r.Kind);
        Assert.Equal(12.5f, r.CooldownLeft);
        Assert.Equal(0f, r.Heal);
        Assert.Equal(0f, r.HungerCost);
    }

    [Fact]
    public void Rest_WithNoCooldownConfigured_NeverStartsOne()
        => Assert.False(CampRules.Rest(Settings(cooldown: 0), true, 10, 100, 80, 0).StartCooldown);

    [Fact]
    public void Rest_ToleratesBadNumbers()
    {
        RestResult r = CampRules.Rest(Settings(), true, float.NaN, 100, float.PositiveInfinity, float.NaN);
        Assert.Equal(RestKind.Rested, r.Kind);
        Assert.Equal(100f, r.Heal);
        Assert.Equal(0f, r.HungerCost); // an infinite hunger value is treated as none
        Assert.Equal(RestKind.SavedOnly, CampRules.Rest(Settings(), true, 5, float.NaN, 50, 0).Kind);
    }

    [Fact]
    public void Cooldown_TicksDownAndStopsAtZero()
    {
        Assert.Equal(7f, CampRules.TickCooldown(10f, 3f));
        Assert.Equal(0f, CampRules.TickCooldown(2f, 3f));
        Assert.Equal(0f, CampRules.TickCooldown(0f, 1f));
        Assert.Equal(0f, CampRules.TickCooldown(-4f, 1f));
        Assert.Equal(5f, CampRules.TickCooldown(5f, 0f));
    }

    // --- placing ---------------------------------------------------------------------------------------------

    [Fact]
    public void CheckPlace_NamesTheFirstReason()
    {
        Assert.Equal(PlaceBlock.None, CampRules.CheckPlace(false, false, false));
        Assert.Equal(PlaceBlock.Dead, CampRules.CheckPlace(true, true, true));
        Assert.Equal(PlaceBlock.Travelling, CampRules.CheckPlace(false, true, true));
        Assert.Equal(PlaceBlock.Conversation, CampRules.CheckPlace(false, false, true));
        Assert.All(new[] { PlaceBlock.Dead, PlaceBlock.Travelling, PlaceBlock.Conversation }, b => Assert.NotEmpty(CampText.Blocked(b)));
        Assert.Empty(CampText.Blocked(PlaceBlock.None));
    }

    [Fact]
    public void Kit_IsUsedUpOnlyByUsePlaceable()
    {
        var catalog = new ItemCatalog(new[]
        {
            new ItemDef("kit", "Kit (test)", ItemCategory.Material, maxStack: 5, placesStation: " campfire "),
            new ItemDef("firewood", "Firewood", ItemCategory.Material, maxStack: 20),
            new ItemDef("bread", "Bread", ItemCategory.Consumable, maxStack: 10, healAmount: 20),
        });
        Assert.Equal("campfire", catalog.Get("kit").PlacesStation); // trimmed
        Assert.True(catalog.Get("kit").IsPlaceable);
        Assert.False(catalog.Get("firewood").IsPlaceable);
        var inv = new Inventory(4, catalog);
        inv.Add("kit", 2);
        inv.Add("firewood", 3);
        inv.Add("bread", 1);
        Assert.Null(ItemActions.UsePlaceable(inv, 1)); // firewood
        Assert.Null(ItemActions.UsePlaceable(inv, 2)); // bread
        Assert.Null(ItemActions.UsePlaceable(inv, 3)); // empty slot
        Assert.Equal(3, inv.CountOf("firewood"));
        Assert.Equal("kit", ItemActions.UsePlaceable(inv, 0)?.Id);
        Assert.Equal(1, inv.CountOf("kit"));
        Assert.Equal("kit", ItemActions.UsePlaceable(inv, 0)?.Id);
        Assert.Equal(0, inv.CountOf("kit"));
    }

    [Fact]
    public void ThePlaceableTooltip_SaysHowToUseIt()
    {
        var kit = new ItemDef("kit", "Kit (test)", ItemCategory.Material, maxStack: 5, placesStation: "campfire");
        Assert.Contains(ItemText.Lines(kit), l => l.Contains("Right-click"));
        Assert.DoesNotContain(ItemText.Lines(new ItemDef("firewood", "Firewood")), l => l.Contains("Right-click"));
    }

    [Fact]
    public void CampText_ReadsWell()
    {
        Assert.Equal("Campfire set up. Press H near it to rest and save.", CampText.Placed("Campfire", "H", moved: false));
        Assert.Contains("moved here", CampText.Placed("Campfire", "H", moved: true));
        var rested = new RestResult(RestKind.Rested, 59.6f, 15f, true, 0f);
        Assert.Equal("Rested at the campfire: +60 health, -15 hunger. Game saved", CampText.Rested(rested, "Campfire"));
        Assert.Equal("Rested at the campfire: +10 health. Game saved", CampText.Rested(new RestResult(RestKind.Rested, 10f, 0f, true, 0f), "Campfire"));
        Assert.Equal("Not rested yet (13 s). Game saved", CampText.Rested(new RestResult(RestKind.SavedOnly, 0f, 0f, false, 12.2f), "Campfire"));
        Assert.Equal("Already well rested. Game saved", CampText.Rested(new RestResult(RestKind.SavedOnly, 0f, 0f, false, 0f), "Campfire"));
        Assert.Equal("", CampText.Rested(new RestResult(RestKind.NotNearCamp, 0f, 0f, false, 0f), "Campfire"));
        Assert.Contains("H to rest", CampText.NearHint("Campfire", "H"));
    }

    // --- camps in the run state ------------------------------------------------------------------------------

    [Fact]
    public void PlaceCamp_WithALimitOfOne_MovesTheCamp()
    {
        var w = new WorldState();
        Assert.Empty(w.PlaceCamp(new CampSpot("village", 10, 20), 1));
        List<CampSpot> removed = w.PlaceCamp(new CampSpot("harbor", 30, 40), 1);
        Assert.Equal(new[] { new CampSpot("village", 10, 20) }, removed);
        Assert.Equal(new[] { new CampSpot("harbor", 30, 40) }, w.Camps);
        Assert.Empty(w.CampsIn("village"));
        Assert.Single(w.CampsIn("harbor"));
    }

    [Fact]
    public void PlaceCamp_KeepsTheNewestUpToTheLimit()
    {
        var w = new WorldState();
        w.PlaceCamp(new CampSpot("a", 1, 1), 2);
        w.PlaceCamp(new CampSpot("a", 2, 2), 2);
        List<CampSpot> removed = w.PlaceCamp(new CampSpot("b", 3, 3), 2);
        Assert.Equal(new[] { new CampSpot("a", 1, 1) }, removed);
        Assert.Equal(new[] { new CampSpot("a", 2, 2), new CampSpot("b", 3, 3) }, w.Camps);
        w.PlaceCamp(new CampSpot("b", 4, 4), 0); // a limit below 1 still keeps the newest one
        Assert.Equal(new[] { new CampSpot("b", 4, 4) }, w.Camps);
    }

    [Fact]
    public void PlaceCamp_IgnoresSpotsWithNoAreaOrANonFinitePosition()
    {
        var w = new WorldState();
        Assert.Empty(w.PlaceCamp(new CampSpot("", 1, 1), 1));
        Assert.Empty(w.PlaceCamp(new CampSpot("a", float.NaN, 1), 1));
        Assert.Empty(w.PlaceCamp(new CampSpot("a", 1, float.PositiveInfinity), 1));
        Assert.Empty(w.Camps);
    }

    [Fact]
    public void Camps_SurviveToSaveAndFromSave()
    {
        var w = new WorldState { CurrentArea = "village" };
        w.PlaceCamp(new CampSpot("village", 123.5f, -40.25f), 1);
        List<CampSaveData> saved = w.CampsToSave();
        Assert.Equal(new[] { ("village", 123.5f, -40.25f) }, saved.Select(c => (c.Area, c.X, c.Y)));
        WorldState back = WorldState.FromSave("village", w.ToSave(), w.ObjectsToSave(), saved);
        Assert.Equal(w.Camps, back.Camps);
    }

    [Fact]
    public void LoadCamps_SkipsBrokenEntries_AndReplacesWhatWasThere()
    {
        var w = new WorldState();
        w.PlaceCamp(new CampSpot("old", 1, 1), 1);
        w.LoadCamps(new CampSaveData?[]
        {
            null,
            new CampSaveData { Area = "", X = 1, Y = 1 },
            new CampSaveData { Area = "x", X = float.NaN, Y = 1 },
            new CampSaveData { Area = "village", X = 5, Y = 6 },
        });
        Assert.Equal(new[] { new CampSpot("village", 5, 6) }, w.Camps);
        w.LoadCamps(null);
        Assert.Empty(w.Camps);
        Assert.Empty(WorldState.FromSave("village", null).Camps);
    }

    // --- save v9 ---------------------------------------------------------------------------------------------

    [Fact]
    public void Save_IsVersion9_AndKeepsCamps()
    {
        Assert.Equal(9, SaveSerializer.CurrentVersion);
        var data = new SaveGameData { Area = "village" };
        data.Camps.Add(new CampSaveData { Area = "harbor", X = 12.5f, Y = 99f });
        string json = SaveSerializer.ToJson(data);
        Assert.Contains("\"version\": 9", json);
        Assert.Contains("\"camps\":", json);
        Assert.True(SaveSerializer.TryFromJson(json, out SaveGameData? back, out string err), err);
        Assert.Equal(9, back!.Version);
        CampSaveData c = Assert.Single(back.Camps);
        Assert.Equal(("harbor", 12.5f, 99f), (c.Area, c.X, c.Y));
        Assert.Empty(SaveSerializer.Migrate(back, "village", _ => true)); // nothing to migrate
        Assert.Single(back.Camps);
    }

    [Fact]
    public void AV8Save_MigratesToV9_WithNoCamps()
    {
        const string v8 = """
        { "version": 8, "area": "village",
          "player": { "x": 1, "y": 2, "health": 50, "hungerFraction": 0.4, "inventory": [], "equipment": {} } }
        """;
        Assert.True(SaveSerializer.TryFromJson(v8, out SaveGameData? d, out string err), err);
        Assert.Empty(d!.Camps);
        List<string> notes = SaveSerializer.Migrate(d, "village", _ => true);
        Assert.Contains(notes, n => n.Contains("v9") && n.Contains("camp"));
        Assert.Equal(9, d.Version);
        Assert.Empty(d.Camps);
        Assert.Equal(0.4f, d.Player.HungerFraction); // everything else is untouched
        Assert.Equal(50f, d.Player.Health);
        Assert.Empty(WorldState.FromSave(d.Area, d.World, d.Objects, d.Camps).Camps);
    }

    [Fact]
    public void AnOldSave_WalksTheWholeChainToV9()
    {
        Assert.True(SaveSerializer.TryFromJson("""{ "version": 1, "player": { "x": 1, "y": 2, "health": 80 } }""", out SaveGameData? d, out _));
        SaveSerializer.Migrate(d!, "village");
        Assert.Equal(9, d!.Version);
        Assert.Empty(d.Camps);
    }

    [Fact]
    public void ACampInAnAreaThatNoLongerExists_IsKeptInTheSaveButNeverSpawns()
    {
        // The save keeps it (nothing deletes data on load); LevelBuilder only spawns camps of loaded areas.
        var data = new SaveGameData { Version = 9, Area = "village" };
        data.Camps.Add(new CampSaveData { Area = "gone", X = 1, Y = 1 });
        SaveSerializer.Migrate(data, "village", id => id == "village");
        WorldState w = WorldState.FromSave(data.Area, data.World, data.Objects, data.Camps);
        Assert.Single(w.Camps);
        Assert.Empty(w.CampsIn("village"));
    }

    [Fact]
    public void TryFromJson_FillsAMissingCampList()
    {
        Assert.True(SaveSerializer.TryFromJson("""{ "version": 9, "camps": null }""", out SaveGameData? d, out _));
        Assert.NotNull(d!.Camps);
    }

    [Fact]
    public void PlaceThenSaveThenLoad_RestoresTheCamp()
    {
        var w = new WorldState { CurrentArea = "village" };
        w.PlaceCamp(new CampSpot("village", 200, 100), 1);
        var save = new SaveGameData { Area = "village", World = w.ToSave(), Objects = w.ObjectsToSave(), Camps = w.CampsToSave() };
        Assert.True(SaveSerializer.TryFromJson(SaveSerializer.ToJson(save), out SaveGameData? back, out string err), err);
        SaveSerializer.Migrate(back!, "village", _ => true);
        WorldState loaded = WorldState.FromSave(back!.Area, back.World, back.Objects, back.Camps);
        Assert.Equal(new[] { new CampSpot("village", 200, 100) }, loaded.CampsIn("village"));
    }

    // --- events ----------------------------------------------------------------------------------------------

    [Fact]
    public void CampEvents_TravelOnTheBus()
    {
        var bus = new EventBus();
        var seen = new List<GameEvent>();
        using IDisposable sub = bus.Subscribe<GameEvent>(seen.Add);
        bus.Publish(new CampPlaced("village"));
        bus.Publish(new RestedAtCamp("village", 40f));
        Assert.Equal(new GameEvent[] { new CampPlaced("village"), new RestedAtCamp("village", 40f) }, seen);
    }

    // --- keys blocked during a conversation --------------------------------------------------------------------

    [Fact]
    public void ConversationBlocks_TheWindowsAndTheCampKey()
        => Assert.Equal(new[] { "inventory", "journal", "crafting", "options", "rest" }, ConversationInput.BlockedActions);
}
