using System.Globalization;
using System.Text.RegularExpressions;
using Game.Core.Combat;
using Game.Core.Events;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.Survival;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Hunger: the engine-free meter, food rules, text, save v8, and the shipped data and wiring (read as text, no Godot).</summary>
public class HungerTests
{
    private static ItemDef Bread(float heal = 20f, float hunger = 30f) =>
        new("bread", "Bread", ItemCategory.Consumable, maxStack: 10, healAmount: heal, hungerRestore: hunger);

    // --- settings --------------------------------------------------------------------------------------------

    [Fact]
    public void Defaults_DrainAFullMeterInTenMinutes()
    {
        var s = new HungerSettings();
        Assert.Equal(100f, s.Max);
        Assert.Equal(100f / 600f, s.DrainPerSecond, 5);
        Assert.Equal(10f, s.MinutesFullToEmpty, 3);
        Assert.Equal(2f, s.StarvationDamage);
        Assert.Equal(3f, s.StarvationInterval);
    }

    [Fact]
    public void Settings_RejectNonsense()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HungerSettings(max: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HungerSettings(max: float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HungerSettings(minutesFullToEmpty: 0));
        Assert.Throws<ArgumentException>(() => new HungerSettings(peckishBelow: 0.3f, hungryBelow: 0.6f));
        Assert.Throws<ArgumentException>(() => new HungerSettings(peckishBelow: 1.5f));
        Assert.Throws<ArgumentException>(() => new HungerSettings(peckishBelow: 0.6f, wellFedAtOrAbove: 0.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HungerSettings(starvationDamage: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HungerSettings(starvationInterval: 0));
        _ = new HungerSettings(starvationDamage: 0); // harmless starvation is allowed (a "no punishment" setting)
    }

    [Theory]
    [InlineData(100f, HungerLevel.WellFed)]
    [InlineData(85f, HungerLevel.WellFed)]
    [InlineData(84.9f, HungerLevel.Fed)]
    [InlineData(60f, HungerLevel.Fed)]
    [InlineData(59.9f, HungerLevel.Peckish)]
    [InlineData(30f, HungerLevel.Peckish)]
    [InlineData(29.9f, HungerLevel.Hungry)]
    [InlineData(0.1f, HungerLevel.Hungry)]
    [InlineData(0f, HungerLevel.Starving)]
    [InlineData(-5f, HungerLevel.Starving)]
    [InlineData(500f, HungerLevel.WellFed)]
    public void LevelFor_UsesTheThresholds(float value, HungerLevel expected) =>
        Assert.Equal(expected, new HungerSettings().LevelFor(value));

    [Fact]
    public void WellFed_CanBeTurnedOff() =>
        Assert.Equal(HungerLevel.Fed, new HungerSettings(wellFedAtOrAbove: 1.01f).LevelFor(100f));

    [Fact]
    public void LevelsAreOrderedBestToWorst() =>
        Assert.True(HungerLevel.WellFed < HungerLevel.Fed && HungerLevel.Fed < HungerLevel.Peckish
            && HungerLevel.Peckish < HungerLevel.Hungry && HungerLevel.Hungry < HungerLevel.Starving);

    // --- state: drain ----------------------------------------------------------------------------------------

    [Fact]
    public void StartsFull()
    {
        var h = new HungerState();
        Assert.Equal(100f, h.Current);
        Assert.Equal(1f, h.Fraction);
        Assert.Equal(HungerLevel.WellFed, h.Level);
        Assert.False(h.IsEmpty);
    }

    [Fact]
    public void Tick_Drains_AndClampsAtZero()
    {
        var h = new HungerState();
        h.Tick(60f);
        Assert.Equal(90f, h.Current, 3);
        h.Tick(100000f);
        Assert.Equal(0f, h.Current);
        Assert.True(h.IsEmpty && h.IsStarving);
        h.Tick(5f);
        Assert.Equal(0f, h.Current);
    }

    [Fact]
    public void Tick_DoesNothingWhilePaused_OrForBadTimes()
    {
        var h = new HungerState();
        HungerTick t = h.Tick(300f, paused: true);
        Assert.Equal(100f, h.Current);
        Assert.False(t.LevelChanged);
        Assert.Equal(0f, t.Damage);
        h.Tick(-5f);
        h.Tick(float.NaN);
        h.Tick(float.PositiveInfinity);
        h.Tick(0f);
        Assert.Equal(100f, h.Current);
    }

    [Fact]
    public void PausedAtZero_NoStarvationTimeBuildsUp()
    {
        var h = new HungerState();
        h.Set(0f);
        Assert.Equal(0f, h.Tick(100f, paused: true).Damage);
        Assert.Equal(0f, h.StarvationTimer);
    }

    [Fact]
    public void LevelChanges_AreReportedOnceEach_InOrder()
    {
        var h = new HungerState();
        var seen = new List<HungerLevel>();
        float t = 0f;
        while (!h.IsStarving && t < 2000f)
        {
            HungerTick r = h.Tick(1f);
            t += 1f;
            if (r.LevelChanged)
            {
                Assert.True(r.Worsened);
                Assert.Equal(h.Level, r.Level);
                seen.Add(r.Level);
            }
        }
        Assert.Equal(new[] { HungerLevel.Fed, HungerLevel.Peckish, HungerLevel.Hungry, HungerLevel.Starving }, seen);
        Assert.InRange(t, 599f, 602f); // about ten minutes from full to empty
    }

    [Fact]
    public void WarningTimes_AreSpacedOutOnTheDefaults()
    {
        // Peckish after ~4 min, Hungry after ~7 min, empty after ~10 min: a 3 minute warning before starving.
        var h = new HungerState();
        float peckish = 0, hungry = 0, t = 0;
        while (!h.IsStarving && t < 2000)
        {
            t++;
            HungerTick r = h.Tick(1f);
            if (r.LevelChanged && r.Level == HungerLevel.Peckish) peckish = t;
            if (r.LevelChanged && r.Level == HungerLevel.Hungry) hungry = t;
        }
        Assert.InRange(peckish, 238f, 243f);
        Assert.InRange(hungry, 418f, 422f);
        Assert.InRange(t - hungry, 175f, 185f);
    }

    // --- state: starvation -----------------------------------------------------------------------------------

    [Fact]
    public void Starvation_TicksEveryInterval_AfterAFirstFullInterval()
    {
        var h = new HungerState();
        h.Set(0f);
        Assert.Equal(0f, h.Tick(2.9f).Damage);
        Assert.Equal(2f, h.Tick(0.2f).Damage);
        Assert.Equal(0f, h.Tick(2.5f).Damage);
        Assert.Equal(2f, h.Tick(0.6f).Damage);
    }

    [Fact]
    public void Starvation_StartsWhenTheMeterEmptiesMidTick()
    {
        var h = new HungerState();
        h.Set(0.5f); // 3 s of food left at the default drain
        HungerTick t = h.Tick(4f); // empties after 3 s; 1 s of starvation timer
        Assert.True(t.LevelChanged);
        Assert.Equal(0f, t.Damage);
        Assert.Equal(1f, h.StarvationTimer, 2);
        Assert.Equal(2f, h.Tick(2.01f).Damage);
    }

    [Fact]
    public void Starvation_ASingleHugeFrame_IsCapped()
    {
        var h = new HungerState();
        h.Set(0f);
        float dmg = h.Tick(10000f).Damage;
        Assert.Equal(HungerState.MaxTicksPerCall * 2f, dmg);
        Assert.True(h.StarvationTimer < 3f);
    }

    [Fact]
    public void Starvation_StopsWhenFed_AndRestartsFromScratch()
    {
        var h = new HungerState();
        h.Set(0f);
        h.Tick(2f);
        Assert.Equal(2f, h.StarvationTimer, 3);
        Assert.Equal(30f, h.Restore(30f));
        Assert.Equal(0f, h.StarvationTimer);
        Assert.Equal(0f, h.Tick(10f).Damage);
        h.Set(0f);
        Assert.Equal(0f, h.Tick(2.9f).Damage); // a full new interval again
    }

    [Fact]
    public void Starvation_CanKill_ButTheWarningsComeFirst()
    {
        // Full meter, full health: simulate 1 s frames. The player is warned (Peckish, Hungry, Starving) long before
        // health starts to drop, and starving from 100 health to death takes 150 s with the defaults (2 per 3 s).
        var h = new HungerState();
        var hp = new HealthState(100f);
        float t = 0f, starvingAt = -1f, firstDamageAt = -1f, deadAt = -1f;
        var warned = new List<HungerLevel>();
        while (!hp.IsDead && t < 5000f)
        {
            t++;
            HungerTick r = h.Tick(1f);
            if (r.LevelChanged && r.Worsened) warned.Add(r.Level);
            if (r.LevelChanged && r.Level == HungerLevel.Starving) starvingAt = t;
            if (r.Damage > 0f)
            {
                if (firstDamageAt < 0) firstDamageAt = t;
                hp.ApplyUnblockableDamage(r.Damage);
            }
        }
        Assert.True(hp.IsDead);
        Assert.Equal(new[] { HungerLevel.Fed, HungerLevel.Peckish, HungerLevel.Hungry, HungerLevel.Starving }, warned);
        Assert.True(firstDamageAt > starvingAt);
        Assert.InRange(firstDamageAt - starvingAt, 2f, 4f);
        deadAt = t;
        Assert.InRange(deadAt - starvingAt, 148f, 156f);
    }

    [Fact]
    public void Starvation_IgnoresInvulnerabilityFrames()
    {
        var hp = new HealthState(50f);
        Assert.True(hp.ApplyDamage(5f, invulnerabilityAfterHit: 1f).Applied);
        Assert.True(hp.IsInvulnerable);
        Assert.False(hp.ApplyDamage(5f).Applied); // a normal hit is blocked now
        DamageResult r = hp.ApplyUnblockableDamage(2f);
        Assert.True(r.Applied);
        Assert.Equal(43f, hp.Current);
        Assert.True(hp.IsInvulnerable); // and it neither cleared nor extended them
    }

    // --- state: eating, set ---------------------------------------------------------------------------------

    [Fact]
    public void Restore_AddsClamped_AndReportsWhatWasAdded()
    {
        var h = new HungerState();
        h.Set(20f);
        Assert.Equal(30f, h.Restore(30f));
        Assert.Equal(50f, h.Current);
        Assert.Equal(50f, h.Restore(500f));
        Assert.Equal(100f, h.Current);
        Assert.Equal(0f, h.Restore(10f));
        Assert.Equal(0f, h.Restore(-5f));
        Assert.Equal(0f, h.Restore(float.NaN));
        Assert.Equal(100f, h.Current);
    }

    [Fact]
    public void Restore_ChangesTheLevel()
    {
        var h = new HungerState();
        h.Set(10f);
        Assert.Equal(HungerLevel.Hungry, h.Level);
        h.Restore(30f);
        Assert.Equal(HungerLevel.Peckish, h.Level);
        h.Restore(30f);
        Assert.Equal(HungerLevel.Fed, h.Level);
    }

    [Fact]
    public void Set_ClampsAndRepairs()
    {
        var h = new HungerState();
        h.Set(-10f);
        Assert.Equal(0f, h.Current);
        h.Set(1000f);
        Assert.Equal(100f, h.Current);
        h.Set(float.NaN);
        Assert.Equal(100f, h.Current);
        h.SetFraction(0.25f);
        Assert.Equal(25f, h.Current);
        Assert.Equal(HungerLevel.Hungry, h.Level);
        h.SetFraction(7f);
        Assert.Equal(100f, h.Current);
        h.SetFraction(float.NaN);
        Assert.Equal(100f, h.Current);
        h.Set(5f);
        h.Reset();
        Assert.Equal(100f, h.Current);
    }

    [Fact]
    public void CustomSettings_AreUsed()
    {
        var h = new HungerState(new HungerSettings(max: 50f, minutesFullToEmpty: 1f, peckishBelow: 0.5f, hungryBelow: 0.2f, starvationDamage: 5f, starvationInterval: 1f));
        h.Tick(30f);
        Assert.Equal(25f, h.Current, 3);
        h.Tick(30f);
        Assert.Equal(0f, h.Current);
        Assert.Equal(5f, h.Tick(1f).Damage);
    }

    // --- food ------------------------------------------------------------------------------------------------

    [Fact]
    public void Food_AtFullHealthAndFullHunger_IsRefusedWithAMessage()
    {
        FoodUse u = FoodRules.Evaluate(Bread(), 100, 100, 100, 100);
        Assert.False(u.Allowed);
        Assert.Contains("not hungry", u.Refusal);
        Assert.Contains("full health", u.Refusal);
    }

    [Fact]
    public void Food_WhenOnlyHungry_StillFeeds_WhenOnlyHurt_StillHeals()
    {
        FoodUse hungry = FoodRules.Evaluate(Bread(), 100, 100, 40, 100);
        Assert.True(hungry.Allowed);
        Assert.Equal(0f, hungry.Heal);
        Assert.Equal(30f, hungry.Hunger);

        FoodUse hurt = FoodRules.Evaluate(Bread(), 70, 100, 100, 100);
        Assert.True(hurt.Allowed);
        Assert.Equal(20f, hurt.Heal);
        Assert.Equal(0f, hurt.Hunger);
    }

    [Fact]
    public void Food_AmountsAreLimitedToWhatFits()
    {
        FoodUse u = FoodRules.Evaluate(Bread(), 95, 100, 90, 100);
        Assert.True(u.Allowed);
        Assert.Equal(5f, u.Heal);
        Assert.Equal(10f, u.Hunger);
    }

    [Fact]
    public void Food_HealOnlyAndHungerOnlyItems_GetTheRightRefusal()
    {
        FoodUse healOnly = FoodRules.Evaluate(Bread(20, 0), 100, 100, 10, 100); // hunger doesn't matter for a pure heal
        Assert.False(healOnly.Allowed);
        Assert.Equal("Already at full health", healOnly.Refusal);

        FoodUse feedOnly = FoodRules.Evaluate(Bread(0, 30), 10, 100, 100, 100);
        Assert.False(feedOnly.Allowed);
        Assert.Equal("You're not hungry", feedOnly.Refusal);
        Assert.True(FoodRules.Evaluate(Bread(0, 30), 10, 100, 50, 100).Allowed);
    }

    [Fact]
    public void Food_WithoutAHungerMeter_BehavesLikeBefore()
    {
        Assert.False(FoodRules.Evaluate(Bread(), 100, 100, null, null).Allowed);
        FoodUse u = FoodRules.Evaluate(Bread(), 50, 100, null, null);
        Assert.True(u.Allowed);
        Assert.Equal(20f, u.Heal);
        Assert.Equal(0f, u.Hunger);
        Assert.False(FoodRules.Evaluate(Bread(0, 30), 50, 100, null, null).Allowed); // feeds only: nothing to feed
    }

    [Fact]
    public void Food_WithNoEffectsAtAll_IsAlwaysUsable() =>
        Assert.True(FoodRules.Evaluate(Bread(0, 0), 100, 100, 100, 100).Allowed);

    [Fact]
    public void ItemDef_HungerRestore_IsSanitised()
    {
        Assert.Equal(0f, Bread(20, -5).HungerRestore);
        Assert.Equal(0f, Bread(20, float.NaN).HungerRestore);
        Assert.Equal(30f, Bread().HungerRestore);
        Assert.Equal(0f, new ItemDef("x", "X").HungerRestore);
    }

    // --- text ------------------------------------------------------------------------------------------------

    [Fact]
    public void Tooltip_ShowsTheHungerLine_OnlyForFood()
    {
        List<string> lines = ItemText.Lines(Bread(), 1);
        Assert.Contains("Restores 20 health", lines);
        Assert.Contains("Restores 30 hunger", lines);
        Assert.DoesNotContain(ItemText.Lines(Bread(20, 0), 1), l => l.Contains("hunger"));
        Assert.DoesNotContain(ItemText.Lines(new ItemDef("wood", "Wood"), 1), l => l.Contains("hunger"));
    }

    [Fact]
    public void Text_NamesWarningsAndMessages()
    {
        Assert.Equal("Starving", HungerText.LevelName(HungerLevel.Starving));
        Assert.Equal("", HungerText.Warning(HungerLevel.Fed));
        Assert.Equal("", HungerText.Warning(HungerLevel.WellFed));
        Assert.Contains("peckish", HungerText.Warning(HungerLevel.Peckish));
        Assert.Contains("hungry", HungerText.Warning(HungerLevel.Hungry));
        Assert.Contains("starving", HungerText.Warning(HungerLevel.Starving));
        Assert.Contains("losing health", HungerText.Warning(HungerLevel.Starving));
        Assert.Equal("You are no longer starving", HungerText.Relief(HungerLevel.Starving, HungerLevel.Hungry));
        Assert.Equal("", HungerText.Relief(HungerLevel.Hungry, HungerLevel.Fed));
        Assert.Equal("62 / 100", HungerText.Meter(61.2f, 100f));
        Assert.Equal("1 / 100", HungerText.Meter(0.01f, 100f));
        Assert.Equal("0 / 100", HungerText.Meter(0f, 100f));
        Assert.Equal("Ate Bread (+20 health, +30 hunger)", HungerText.Eaten("Bread", 20f, 30f));
        Assert.Equal("Ate Bread (+30 hunger)", HungerText.Eaten("Bread", 0f, 30f));
        Assert.Equal("Ate Bread (+5 health)", HungerText.Eaten("Bread", 5f, 0f));
        Assert.Equal("Ate Bread", HungerText.Eaten("Bread", 0f, 0f));
        Assert.Equal("", HungerText.TooltipLine(0f));
    }

    [Fact]
    public void LevelChangedEvent_TravelsOnTheBus()
    {
        var bus = new EventBus();
        HungerLevelChanged? got = null;
        using IDisposable sub = bus.Subscribe<HungerLevelChanged>(e => got = e);
        bus.Publish(new HungerLevelChanged(HungerLevel.Hungry, HungerLevel.Starving));
        Assert.Equal(new HungerLevelChanged(HungerLevel.Hungry, HungerLevel.Starving), got);
    }

    // --- save v8 (the format is v9 now; the camp tests cover that step) ---------------------------------------------------------------------------------------------

    [Fact]
    public void Save_KeepsHunger_SinceVersion8()
    {
        Assert.True(SaveSerializer.CurrentVersion >= 8);
        var data = new SaveGameData { Area = "village" };
        data.Player.HungerFraction = 0.25f;
        string json = SaveSerializer.ToJson(data);
        Assert.Contains("\"hungerFraction\": 0.25", json);
        Assert.True(SaveSerializer.TryFromJson(json, out SaveGameData? back, out string err), err);
        Assert.Equal(SaveSerializer.CurrentVersion, back!.Version);
        Assert.Equal(0.25f, back.Player.HungerFraction);
    }

    [Fact]
    public void AV7Save_MigratesToFullHunger()
    {
        const string v7 = """
        { "version": 7, "area": "village",
          "player": { "x": 1, "y": 2, "health": 50, "inventory": [], "equipment": {} } }
        """;
        Assert.True(SaveSerializer.TryFromJson(v7, out SaveGameData? d, out string err), err);
        List<string> notes = SaveSerializer.Migrate(d!, "village", _ => true);
        Assert.Contains(notes, n => n.Contains("v8") && n.Contains("hunger"));
        Assert.Equal(SaveSerializer.CurrentVersion, d!.Version);
        Assert.Equal(1f, d.Player.HungerFraction);
        Assert.Equal(50f, d.Player.Health);
    }

    [Fact]
    public void AV1Save_AlsoEndsUpWithFullHunger()
    {
        Assert.True(SaveSerializer.TryFromJson("""{ "version": 1, "player": { "x": 1, "y": 2, "health": 80 } }""", out SaveGameData? d, out _));
        SaveSerializer.Migrate(d!, "village");
        Assert.Equal(SaveSerializer.CurrentVersion, d!.Version);
        Assert.Equal(1f, d.Player.HungerFraction);
    }

    [Fact]
    public void AV8Save_KeepsItsHungerThroughMigrate()
    {
        Assert.True(SaveSerializer.TryFromJson("""{ "version": 8, "area": "village", "player": { "hungerFraction": 0.1 } }""", out SaveGameData? d, out _));
        Assert.DoesNotContain(SaveSerializer.Migrate(d!, "village", _ => true), n => n.Contains("hunger"));
        Assert.Equal(0.1f, d!.Player.HungerFraction);
    }

    [Fact]
    public void AV8SaveWithoutTheField_DefaultsToFull()
    {
        Assert.True(SaveSerializer.TryFromJson("""{ "version": 8, "area": "village", "player": { "health": 3 } }""", out SaveGameData? d, out _));
        Assert.Equal(1f, d!.Player.HungerFraction);
    }

    [Theory]
    [InlineData(0.4f, 0.4f)]
    [InlineData(0f, 0f)]
    [InlineData(-3f, 0f)]
    [InlineData(9f, 1f)]
    [InlineData(float.NaN, 1f)]
    [InlineData(float.PositiveInfinity, 1f)]
    public void RepairHungerFraction_MakesLoadedValuesSafe(float input, float expected) =>
        Assert.Equal(expected, SaveSerializer.RepairHungerFraction(input));

    [Fact]
    public void SavedHunger_RestoresTheMeterWithTheSameProportion_EvenIfTheMaxChanged()
    {
        var before = new HungerState();
        before.Tick(300f); // half empty
        float saved = before.Fraction;
        var after = new HungerState(new HungerSettings(max: 200f));
        after.SetFraction(SaveSerializer.RepairHungerFraction(saved));
        Assert.Equal(0.5f, after.Fraction, 3);
        Assert.Equal(100f, after.Current, 2);
    }

    // --- shipped data and wiring (text) ---------------------------------------------------------------------

    private static float Num(Dictionary<string, string> props, string key) =>
        float.Parse(props[key], CultureInfo.InvariantCulture);

    private static HungerSettings ShippedSettings()
    {
        Dictionary<string, string> p = Tres.Read("resources/survival/hunger.tres").Main;
        return new HungerSettings(Num(p, "MaxHunger"), Num(p, "MinutesFullToEmpty"), Num(p, "PeckishBelow"), Num(p, "HungryBelow"),
            Num(p, "WellFedAtOrAbove"), Num(p, "StarvationDamage"), Num(p, "StarvationInterval"));
    }

    [Fact]
    public void ShippedHunger_IsValid_AndAboutTenMinutesFullToEmpty()
    {
        HungerSettings s = ShippedSettings();
        Assert.InRange(s.MinutesFullToEmpty, 8f, 12f);
        Assert.True(s.StarvationDamage > 0f);
        Assert.Equal(new HungerSettings().DrainPerSecond, s.DrainPerSecond, 5); // the file matches the Core defaults
    }

    [Fact]
    public void ShippedFoods_Feed_AndTheStartingKitBreadExtendsTheMeter()
    {
        foreach (string id in new[] { "bread", "dried_meat" })
        {
            Dictionary<string, string> item = Tres.Read($"resources/items/{id}.tres").Main;
            Assert.True(Num(item, "HungerRestore") > 0f, id);
            Assert.True(Num(item, "HealAmount") > 0f, id); // the old health restore is kept
        }
        Assert.Equal(20f, Num(Tres.Read("resources/items/bread.tres").Main, "HealAmount"));
        Assert.Equal(35f, Num(Tres.Read("resources/items/dried_meat.tres").Main, "HealAmount"));
        Assert.True(Num(Tres.Read("resources/items/dried_meat.tres").Main, "HungerRestore")
                    > Num(Tres.Read("resources/items/bread.tres").Main, "HungerRestore"));
    }

    [Fact]
    public void EveryShippedConsumable_DoesSomething()
    {
        Tres db = Tres.Read("resources/items/item_database.tres");
        foreach (string id in Tres.ExtIds(db.Main, "Items").Where(i => db.Ext[i].EndsWith(".tres")))
        {
            Dictionary<string, string> item = Tres.Read(db.Ext[id]).Main;
            if (Tres.Int(item, "Category", 0) != (int)ItemCategory.Consumable) continue;
            float heal = item.ContainsKey("HealAmount") ? Num(item, "HealAmount") : 0f;
            float feed = item.ContainsKey("HungerRestore") ? Num(item, "HungerRestore") : 0f;
            Assert.True(heal > 0f || feed > 0f, db.Ext[id]);
        }
    }

    [Fact]
    public void ThePlayerScene_HasTheHungerNode_WithTheShippedData()
    {
        string scene = RepoFiles.Read("scenes/player/Player.tscn");
        Assert.Contains("res://src/Nodes/Survival/HungerController.cs", scene);
        Assert.Contains("res://resources/survival/hunger.tres", scene);
        Assert.Matches(new Regex("\\[node name=\"Hunger\" type=\"Node\" parent=\"\\.\"\\]\\s+script = ExtResource\\(\"[^\"]+\"\\)\\s+Data = ExtResource\\(\"[^\"]+\"\\)"), scene);
    }

    [Fact]
    public void TheAdapters_DoTheirPartOfTheWiring()
    {
        string controller = RepoFiles.Read("src/Nodes/Survival/HungerController.cs");
        Assert.Contains("IsDead: false", controller);          // no drain while dead
        Assert.Contains("DialogueController", controller);      // none during a conversation
        Assert.Contains("TakeUnblockableDamage", controller);  // starvation ignores i-frames
        Assert.Contains("GameEvents.Publish(new HungerLevelChanged", controller);
        Assert.Contains("OS.IsDebugBuild()", controller);       // debug keys never ship in release builds

        string inventory = RepoFiles.Read("src/Nodes/Items/PlayerInventory.cs");
        Assert.Contains("FoodRules.Evaluate", inventory);
        Assert.Contains("hunger?.Restore", inventory);

        string save = RepoFiles.Read("src/Nodes/SaveGame.cs");
        Assert.Contains("HungerFraction = ", save);
        Assert.Contains("Hunger?.RestoreFraction(data.Player.HungerFraction)", save);

        string hud = RepoFiles.Read("src/Nodes/UI/Hud.cs");
        Assert.Contains("hunger.Changed += OnHungerChanged", hud);
        Assert.Contains("You starved", hud);

        Assert.Contains("Hunger =>", RepoFiles.Read("src/Nodes/Player.cs"));
    }

    [Fact]
    public void DebugKeys_F6AndF7_AreNotBoundToAnythingElse()
    {
        string project = RepoFiles.Read("project.godot");
        Assert.DoesNotContain("\"physical_keycode\":4194337", project); // F6
        Assert.DoesNotContain("\"physical_keycode\":4194338", project); // F7
        Assert.DoesNotContain("Key.F6", RepoFiles.Read("src/Nodes/InputSetup.cs"));
        Assert.DoesNotContain("Key.F7", RepoFiles.Read("src/Nodes/InputSetup.cs"));
        string controller = RepoFiles.Read("src/Nodes/Survival/HungerController.cs");
        Assert.Contains("Key.F6", controller);
        Assert.Contains("Key.F7", controller);
    }

    [Fact]
    public void HungerWarnings_UseOnlyCuesThatAlreadyExist()
    {
        string controller = RepoFiles.Read("src/Nodes/Survival/HungerController.cs");
        foreach (Match m in Regex.Matches(controller, "CueIds\\.(\\w+)"))
            Assert.Contains($"\"{Regex.Replace(m.Groups[1].Value, "(?<!^)([A-Z])", "_$1").ToLowerInvariant()}\"", RepoFiles.Read("src/Core/Audio/CueIds.cs"));
    }
}
