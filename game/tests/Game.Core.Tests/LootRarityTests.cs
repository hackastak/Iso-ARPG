using System.Globalization;
using Game.Core.Combat;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.Stats;
using Game.Core.World;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Rarity tiers and affixes used by the loot-pass tests (placeholder numbers, like the shipped test affixes).</summary>
internal static class TestLoot
{
    public static LootRules Rules() => new(
        new[]
        {
            new RarityDef("common", "Common", 0, 0, 70),
            new RarityDef("magic", "Magic", 1, 2, 25),
            new RarityDef("rare", "Rare", 3, 4, 5),
        },
        new[]
        {
            new AffixDef("keen", "Keen", StatId.Damage, ModifierKind.Flat, 1, 4, 1, 1, new[] { EquipSlot.MainHand, EquipSlot.Hands }),
            new AffixDef("vital", "Vital", StatId.MaxHealth, ModifierKind.Flat, 5, 20, 1),
            new AffixDef("swift", "Swift", StatId.MoveSpeed, ModifierKind.Flat, 0.03f, 0.08f, 0.01f, 1, new[] { EquipSlot.Feet }),
            new AffixDef("guarded", "Guarded", StatId.Armor, ModifierKind.Flat, 2, 8, 1, 1,
                new[] { EquipSlot.OffHand, EquipSlot.Head, EquipSlot.Body, EquipSlot.Hands, EquipSlot.Feet }),
            new AffixDef("brawn", "Brawn", StatId.Damage, ModifierKind.Flat, 1, 2, 1),
            new AffixDef("bulwark", "Bulwark", StatId.Armor, ModifierKind.Percent, 0.05f, 0.15f, 0.01f, 1,
                new[] { EquipSlot.OffHand, EquipSlot.Head, EquipSlot.Body }),
        });

    public static ItemDef Sword => TestItems.Catalog().Get("iron_sword");
    public static ItemDef Gambeson => TestItems.Catalog().Get("gambeson");

    public static ItemRoll MagicSword() => new("magic", new[]
    {
        new RolledAffix("keen", StatId.Damage, ModifierKind.Flat, 3),
        new RolledAffix("vital", StatId.MaxHealth, ModifierKind.Flat, 12),
    });
}

public class RarityRollTests
{
    [Theory]
    [InlineData(0.0f, "common")]
    [InlineData(0.699f, "common")]
    [InlineData(0.701f, "magic")]
    [InlineData(0.949f, "magic")]
    [InlineData(0.951f, "rare")]
    [InlineData(0.99999f, "rare")]
    public void RollRarity_PicksByWeight(float r, string expected)
        => Assert.Equal(expected, TestLoot.Rules().RollRarity(new ScriptedRandom(r))!.Id);

    [Fact]
    public void RarityChance_IsWeightOverTotal()
    {
        LootRules rules = TestLoot.Rules();
        Assert.Equal(0.70f, rules.RarityChance("common"), 4);
        Assert.Equal(0.25f, rules.RarityChance("magic"), 4);
        Assert.Equal(0.05f, rules.RarityChance("rare"), 4);
        Assert.Equal(0f, LootRules.Empty.RarityChance("rare"));
    }

    [Fact]
    public void NonEquipment_NeverRolls_AndUsesNoRandomness()
    {
        ItemDef bread = TestItems.Catalog().Get("bread");
        Assert.Null(TestLoot.Rules().Roll(bread, new ScriptedRandom())); // an empty script would throw if used
    }

    [Fact]
    public void ACommonRoll_IsAPlainItem()
        => Assert.Null(TestLoot.Rules().Roll(TestLoot.Sword, new ScriptedRandom(0.1f)));

    [Fact]
    public void AMagicRoll_PicksAffixesByWeight_WithRolledValues()
    {
        // rarity 0.8 = magic; count = min + 1 = 2; MainHand pool: keen, vital, brawn (weights 1 each).
        // pick 0.0 -> keen, value t=1 -> 4; pool vital, brawn: pick 0.6 -> brawn, value t=0 -> 1.
        var rng = new ScriptedRandom(0.8f, 0.0f, 0.9999f, 0.6f, 0.0f) { IntOffset = 1 };
        ItemRoll roll = TestLoot.Rules().Roll(TestLoot.Sword, rng)!;
        Assert.Equal("magic", roll.RarityId);
        Assert.Equal(new[]
        {
            new RolledAffix("keen", StatId.Damage, ModifierKind.Flat, 4),
            new RolledAffix("brawn", StatId.Damage, ModifierKind.Flat, 1),
        }, roll.Affixes);
    }

    [Fact]
    public void Affixes_FollowTheSlotFilter_AndCapAtWhatIsEligible()
    {
        LootRules rules = TestLoot.Rules();
        Assert.Equal(new[] { "keen", "vital", "brawn" }, rules.EligibleAffixes(EquipSlot.MainHand).Select(a => a.Id));
        Assert.Equal(new[] { "vital", "swift", "guarded", "brawn" }, rules.EligibleAffixes(EquipSlot.Feet).Select(a => a.Id));
        Assert.Empty(rules.EligibleAffixes(EquipSlot.None));

        List<RolledAffix> six = rules.RollAffixes(EquipSlot.MainHand, 6, new SeededRandom(3));
        Assert.Equal(3, six.Count); // only three can roll on a weapon
        Assert.Equal(3, six.Select(a => a.AffixId).Distinct().Count());
    }

    [Theory]
    [InlineData(0f, 1)]
    [InlineData(0.49f, 2)]  // 1 + 3 * 0.49 = 2.47 -> 2
    [InlineData(0.6f, 3)]   // 2.8 -> 3
    [InlineData(0.9999f, 4)]
    public void AffixValues_RoundToStep_AndStayInRange(float t, float expected)
    {
        var a = new AffixDef("x", "X", StatId.Damage, ModifierKind.Flat, 1, 4, 1);
        Assert.Equal(expected, a.ValueAt(t));
        var pct = new AffixDef("p", "P", StatId.MoveSpeed, ModifierKind.Flat, 0.03f, 0.08f, 0.01f);
        Assert.Equal(0.03f, pct.ValueAt(0f), 4);
        Assert.Equal(0.08f, pct.ValueAt(1f), 4);
        Assert.Equal(0.05f, pct.ValueAt(0.4f), 4);
        Assert.Equal(0.03f, pct.ValueAt(float.NaN), 4);
    }

    [Fact]
    public void SeededRolls_AreDeterministic()
    {
        LootRules rules = TestLoot.Rules();
        ItemDef[] defs = TestItems.Catalog().All.Where(d => d.IsEquipment).ToArray();
        string Run(int seed)
        {
            var rng = new SeededRandom(seed);
            return string.Join("|", Enumerable.Range(0, 200).Select(i => rules.Roll(defs[i % defs.Length], rng)?.ToString() ?? "-"));
        }
        Assert.Equal(Run(1234), Run(1234));
        Assert.NotEqual(Run(1234), Run(4321));
    }

    [Fact]
    public void SeededRolls_RespectTiers_Slots_AndNoDuplicates()
    {
        LootRules rules = TestLoot.Rules();
        var rng = new SeededRandom(99);
        var tally = new Dictionary<string, int> { ["-"] = 0, ["magic"] = 0, ["rare"] = 0 };
        foreach (ItemDef def in new[] { TestLoot.Sword, TestLoot.Gambeson })
            for (int i = 0; i < 5000; i++)
            {
                ItemRoll? roll = rules.Roll(def, rng);
                tally[roll?.RarityId ?? "-"]++;
                if (roll == null) continue;
                RarityDef tier = rules.FindRarity(roll.RarityId)!;
                int eligible = rules.EligibleAffixes(def.Slot).Count;
                Assert.InRange(roll.Affixes.Count, Math.Min(tier.MinAffixes, eligible), Math.Min(tier.MaxAffixes, eligible));
                Assert.Equal(roll.Affixes.Count, roll.Affixes.Select(a => a.AffixId).Distinct().Count());
                foreach (RolledAffix a in roll.Affixes)
                {
                    AffixDef d = rules.FindAffix(a.AffixId)!;
                    Assert.True(d.Allows(def.Slot), $"{a.AffixId} on {def.Slot}");
                    Assert.InRange(a.Value, d.Min, d.Max);
                    Assert.Equal(d.Stat, a.Stat);
                }
            }
        Assert.InRange(tally["-"] / 10000f, 0.66f, 0.74f);
        Assert.InRange(tally["magic"] / 10000f, 0.21f, 0.29f);
        Assert.InRange(tally["rare"] / 10000f, 0.03f, 0.07f);
    }

    [Fact]
    public void Defs_AreSanitised_AndIdsMustBeUnique()
    {
        var r = new RarityDef(" odd ", "", 3, 1, float.NaN);
        Assert.Equal(("odd", "odd", 3, 3, 0f), (r.Id, r.Name, r.MinAffixes, r.MaxAffixes, r.Weight));
        var a = new AffixDef("a", "A", StatId.Armor, ModifierKind.Flat, 9, 2, -1, -5, new[] { EquipSlot.None });
        Assert.Equal((2f, 9f, 0f, 0f), (a.Min, a.Max, a.Step, a.Weight));
        Assert.True(a.Allows(EquipSlot.Feet)); // None is ignored, so no filter = every slot
        Assert.False(a.Allows(EquipSlot.None));
        Assert.Throws<ArgumentException>(() => new RarityDef("", "x", 0, 0, 1));
        Assert.Throws<ArgumentException>(() => new AffixDef("x", "x", StatId.Damage, ModifierKind.Flat, float.NaN, 1));
        Assert.Throws<ArgumentException>(() => new LootRules(new[] { new RarityDef("a", "", 0, 0, 1), new RarityDef("a", "", 0, 0, 1) }, Array.Empty<AffixDef>()));
        Assert.Throws<ArgumentException>(() => new LootRules(Array.Empty<RarityDef>(), new[] { a, a }));
    }

    [Fact]
    public void PlainItems_ShowAsTheBaseTier_UnknownTiersToo()
    {
        LootRules rules = TestLoot.Rules();
        Assert.Equal("common", rules.BaseRarity!.Id);
        Assert.Equal("common", rules.RarityOf(null)!.Id);
        Assert.Equal("magic", rules.RarityOf(TestLoot.MagicSword())!.Id);
        Assert.Equal("common", rules.RarityOf(new ItemRoll("legendary"))!.Id);
        Assert.Null(LootRules.Empty.RarityOf(null));
    }

    [Fact]
    public void Rolls_HaveValueEquality()
    {
        Assert.Equal(TestLoot.MagicSword(), TestLoot.MagicSword());
        Assert.Equal(TestLoot.MagicSword().GetHashCode(), TestLoot.MagicSword().GetHashCode());
        Assert.NotEqual(TestLoot.MagicSword(), new ItemRoll("rare", TestLoot.MagicSword().Affixes));
        Assert.Equal(new ItemStack("iron_sword", 1, TestLoot.MagicSword()), new ItemStack("iron_sword", 1, TestLoot.MagicSword()));
        Assert.NotEqual(new ItemStack("iron_sword", 1, TestLoot.MagicSword()), new ItemStack("iron_sword", 1));
    }
}

public class AffixStatTests
{
    [Fact]
    public void EquippedAffixes_AddToTheItemsOwnModifiers()
    {
        ItemCatalog c = TestItems.Catalog();
        var eq = new Equipment(c);
        StatBlock stats = new BaseStats(100, 0, 0, 1).ToBlock();
        eq.Equip(new ItemStack("iron_sword", 1, TestLoot.MagicSword()));
        eq.Equip(new ItemStack("gambeson", 1, new ItemRoll("rare", new[]
        {
            new RolledAffix("guarded", StatId.Armor, ModifierKind.Flat, 4),
            new RolledAffix("bulwark", StatId.Armor, ModifierKind.Percent, 0.1f),
            new RolledAffix("swift", StatId.MoveSpeed, ModifierKind.Flat, 0.05f),
        })));
        eq.ApplyTo(stats);
        Assert.Equal(8 + 3, stats.Get(StatId.Damage), 3);              // sword 8 + keen 3
        Assert.Equal(100 + 20 + 12, stats.Get(StatId.MaxHealth), 3);   // gambeson 20 + vital 12
        Assert.Equal((8 + 4) * 1.1f, stats.Get(StatId.Armor), 3);      // (gambeson 8 + guarded 4) x 110 %
        Assert.Equal(1f - 0.05f + 0.05f, stats.Get(StatId.MoveSpeed), 3);

        eq.UnequipStack(EquipSlot.MainHand);
        eq.ApplyTo(stats);
        Assert.Equal(0, stats.Get(StatId.Damage), 3);
        Assert.Equal(120, stats.Get(StatId.MaxHealth), 3);
    }

    [Fact]
    public void EquippingAndUnequipping_KeepsEachItemsRoll()
    {
        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(4, c);
        var eq = new Equipment(c);
        var rare = new ItemRoll("rare", new[] { new RolledAffix("brawn", StatId.Damage, ModifierKind.Flat, 2) });
        eq.Equip(new ItemStack("rusty_sword", 1, rare));
        inv.SetSlot(1, new ItemStack("iron_sword", 1, TestLoot.MagicSword()));

        Assert.True(ItemActions.EquipFromInventory(inv, 1, eq));
        Assert.Equal(new ItemStack("iron_sword", 1, TestLoot.MagicSword()), eq.GetStack(EquipSlot.MainHand));
        Assert.Equal(new ItemStack("rusty_sword", 1, rare), inv[1]); // swapped back with its roll

        Assert.True(ItemActions.UnequipToInventory(eq, EquipSlot.MainHand, inv));
        Assert.Equal(new ItemStack("iron_sword", 1, TestLoot.MagicSword()), inv[0]);
        Assert.Null(eq.Get(EquipSlot.MainHand));
        Assert.Null(eq.Equip("rusty_sword")); // the plain overload still works
        Assert.Null(eq.GetStack(EquipSlot.MainHand)!.Value.Roll);
    }

    [Fact]
    public void Stacks_OnlyMergeWithTheSameRoll()
    {
        var c = new ItemCatalog(new[] { new ItemDef("ore", "Ore", ItemCategory.Material, maxStack: 10) });
        var inv = new Inventory(4, c);
        var roll = new ItemRoll("magic");
        Assert.Equal(0, inv.Add("ore", 3));
        Assert.Equal(0, inv.Add(new ItemStack("ore", 2, roll)));
        Assert.Equal(new ItemStack("ore", 3), inv[0]);
        Assert.Equal(new ItemStack("ore", 2, roll), inv[1]);
        Assert.Equal(5, inv.CountOf("ore"));
        Assert.True(inv.Move(1, 0)); // different rolls swap instead of merging
        Assert.Equal(new ItemStack("ore", 2, roll), inv[0]);
        Assert.Equal(new ItemStack("ore", 2, roll), inv.TakeAt(0));
        Assert.Equal(10 + 10 + 10 + 7, inv.RoomFor("ore"));
        Assert.Equal(10 + 10 + 10, inv.RoomFor("ore", roll));
    }

    [Fact]
    public void Tooltips_ShowTheTier_AndListTheAffixes()
    {
        LootRules rules = TestLoot.Rules();
        List<string> lines = ItemText.Lines(TestLoot.Sword, 1, TestLoot.MagicSword(), rules);
        Assert.Equal("Iron sword", lines[0]);
        Assert.Equal("Magic Equipment (Main hand)", lines[1]);
        Assert.Equal(new[] { "+8 Damage", "-5% Move speed", "+3 Damage", "+12 Max health" }, lines.GetRange(2, 4));

        Assert.Equal("Common Equipment (Main hand)", ItemText.Lines(TestLoot.Sword, 1, null, rules)[1]);
        Assert.Equal("Consumable", ItemText.Lines(TestItems.Catalog().Get("bread"), 2, null, rules)[1]);
        Assert.Equal("Equipment (Main hand)", ItemText.Lines(TestLoot.Sword)[1]); // no rules: as before
        Assert.Equal(new[] { "+3 Damage", "+12 Max health" }, ItemText.AffixLines(TestLoot.MagicSword()));
    }
}

public class EnemyStatsTests
{
    [Fact]
    public void CombatNumbers_ComeFromTheStatBlock()
    {
        StatBlock s = new BaseStats(40, 0, 0, 1).ToBlock();
        Assert.Equal(95f, CombatantStats.MoveSpeedPx(s, 95f), 3);
        Assert.Equal(8f, CombatantStats.AttackDamage(s, 8f), 3);
        Assert.Equal(12f, CombatantStats.DamageTaken(s, 12f), 3);

        s.SetSource("elite", new[]
        {
            new StatModifier(StatId.MoveSpeed, ModifierKind.Flat, 0.1f),
            new StatModifier(StatId.Damage, ModifierKind.Flat, 2),
            new StatModifier(StatId.Armor, ModifierKind.Flat, 25),
        });
        Assert.Equal(104.5f, CombatantStats.MoveSpeedPx(s, 95f), 3);
        Assert.Equal(10f, CombatantStats.AttackDamage(s, 8f), 3);
        Assert.Equal(16f, CombatantStats.DamageTaken(s, 20f), 3); // 25 armour = -20 %
        s.SetSource("curse", new[] { new StatModifier(StatId.Damage, ModifierKind.Flat, -50) });
        Assert.Equal(0f, CombatantStats.AttackDamage(s, 8f)); // never negative
    }

    [Fact]
    public void BaseStats_DefaultsMatchStatsData()
    {
        Assert.Equal(new BaseStats(100, 0, 0, 1), BaseStats.Default);
        string data = RepoFiles.Read("src/Data/StatsData.cs");
        Assert.Contains("MaxHealth { get; set; } = 100f;", data);
        Assert.Contains("Damage { get; set; } = 0f;", data);
        Assert.Contains("Armor { get; set; } = 0f;", data);
        Assert.Contains("MoveSpeed { get; set; } = 1f;", data);
    }

    [Fact]
    public void TheShippedBandit_KeepsItsOldNumbers()
    {
        Tres bandit = Tres.Read("resources/enemies/bandit.tres");
        Assert.False(bandit.Main.ContainsKey("MaxHealth"));
        Assert.False(bandit.Main.ContainsKey("MoveSpeed"));
        string statsPath = bandit.Ext[Assert.Single(Tres.ExtIds(bandit.Main, "Stats"))];
        Assert.Equal("resources/stats/bandit_stats.tres", statsPath);

        BaseStats b = ShippedStats.Read(statsPath);
        StatBlock s = b.ToBlock();
        float speed = ShippedStats.F(bandit.Main, "Speed", 90f);
        Tres slash = Tres.Read(bandit.Ext[Assert.Single(Tres.ExtIds(bandit.Main, "Attack"))]);

        Assert.Equal(40f, s.Get(StatId.MaxHealth));                                                // was EnemyData.MaxHealth 40
        Assert.Equal(95f, CombatantStats.MoveSpeedPx(s, speed));                                    // was EnemyData.MoveSpeed 95
        Assert.Equal(8f, CombatantStats.AttackDamage(s, ShippedStats.F(slash.Main, "Damage", 10f))); // bandit slash 8
        Assert.Equal(1f, DamageCalc.ArmorMultiplier(s.Get(StatId.Armor)));                          // no armour, as before
    }

    [Fact]
    public void TheOldEnemyFields_AreGone()
    {
        string enemyData = RepoFiles.Read("src/Data/EnemyData.cs");
        Assert.DoesNotContain("public float MaxHealth", enemyData);
        Assert.DoesNotContain("public float MoveSpeed", enemyData);
        Assert.Contains("public StatsData? Stats", enemyData);
        Assert.DoesNotContain("FlatReduction", RepoFiles.Read("src/Nodes/Combat/Hurtbox.cs"));
        string enemy = RepoFiles.Read("src/Nodes/Enemies/Enemy.cs");
        Assert.Contains("CombatantStats.AttackDamage(Stats", enemy);
        Assert.Contains("CombatantStats.MoveSpeedPx(Stats", enemy);
        Assert.Contains("_hurtbox.Armor = Stats.Get(StatId.Armor)", enemy);
        Assert.DoesNotContain("Data.MaxHealth", enemy);
        Assert.DoesNotContain("Data.MoveSpeed", enemy);
    }
}

public class ShippedLootRulesTests
{
    [Fact]
    public void TheTiers_AreCommonMagicRare()
    {
        LootRules rules = ShippedStats.LootRules();
        Assert.Equal(new[] { "common", "magic", "rare" }, rules.Rarities.Select(r => r.Id));
        Assert.Equal(new[] { (0, 0), (1, 2), (3, 4) }, rules.Rarities.Select(r => (r.MinAffixes, r.MaxAffixes)));
        Assert.Equal("common", rules.BaseRarity!.Id);
        Assert.True(rules.RarityChance("common") > rules.RarityChance("magic"));
        Assert.True(rules.RarityChance("magic") > rules.RarityChance("rare"));
    }

    [Fact]
    public void EverySlot_HasAffixes_AndTheExamplesAreMarkedAsTestData()
    {
        LootRules rules = ShippedStats.LootRules();
        Assert.NotEmpty(rules.Affixes);
        foreach (EquipSlot slot in Enum.GetValues<EquipSlot>().Where(s => s != EquipSlot.None))
            Assert.True(rules.EligibleAffixes(slot).Count >= 3, $"{slot} needs at least 3 affixes for Rare items");
        foreach (AffixDef a in rules.Affixes)
        {
            Assert.StartsWith("test_", a.Id);
            Assert.Contains("(test)", a.Name);
        }
        Assert.Contains(rules.Affixes, a => a.Stat == StatId.Damage);
        Assert.Contains(rules.Affixes, a => a.Stat == StatId.MaxHealth);
        Assert.Contains(rules.Affixes, a => a.Stat == StatId.MoveSpeed);
        Assert.Contains(rules.Affixes, a => a.Stat == StatId.Armor);
    }

    [Fact]
    public void BanditDrops_RollRarity_ChestsStayPlain()
    {
        Assert.Contains("\nRollRarity = true", RepoFiles.Read("resources/loot/bandit_loot.tres"));
        Assert.DoesNotContain("RollRarity = true", RepoFiles.Read("resources/loot/chest_supplies.tres"));
        Assert.Contains("DefaultPath = \"res://resources/loot/loot_rules.tres\"", RepoFiles.Read("src/Data/LootRulesData.cs"));
    }

    [Fact]
    public void TheFlagsHint_MatchesTheEquipSlotOrder()
    {
        string src = RepoFiles.Read("src/Data/AffixData.cs");
        string names = string.Join(",", Enum.GetValues<EquipSlot>().Where(s => s != EquipSlot.None).OrderBy(s => (int)s));
        Assert.Contains($"PropertyHint.Flags, \"{names}\"", src);
    }
}

public class LootSaveTests
{
    private static readonly ItemRoll Rare = new("rare", new[]
    {
        new RolledAffix("guarded", StatId.Armor, ModifierKind.Flat, 5),
        new RolledAffix("bulwark", StatId.Armor, ModifierKind.Percent, 0.12f),
        new RolledAffix("vital", StatId.MaxHealth, ModifierKind.Flat, 9),
    });

    [Fact]
    public void Rolls_RoundTrip_InTheBag_TheGear_AndOnTheGround()
    {
        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(6, c);
        var eq = new Equipment(c);
        inv.SetSlot(2, new ItemStack("iron_sword", 1, TestLoot.MagicSword()));
        inv.SetSlot(3, new ItemStack("bread", 4));
        eq.Equip(new ItemStack("gambeson", 1, Rare));
        eq.Equip("rusty_sword");
        var world = new WorldState { CurrentArea = "village" };
        world.Area("village").SetGroundItems(new[]
        {
            new GroundItem("iron_sword", 1, 3, 4, TestLoot.MagicSword()),
            new GroundItem("bread", 2, 5, 6),
        });

        var save = new SaveGameData { Area = "village", World = world.ToSave() };
        SaveSerializer.CaptureLoadout(inv, eq, save.Player);
        string json = SaveSerializer.ToJson(save);
        Assert.Contains("\"rarity\": \"magic\"", json);
        Assert.Contains("\"stat\": \"Damage\"", json);
        Assert.Contains("\"kind\": \"Percent\"", json);

        Assert.True(SaveSerializer.TryFromJson(json, out SaveGameData? back, out string err), err);
        Assert.Empty(SaveSerializer.Migrate(back!, "village", _ => true));
        var inv2 = new Inventory(6, c);
        var eq2 = new Equipment(c);
        Assert.Empty(SaveSerializer.RestoreLoadout(back!.Player, inv2, eq2));
        Assert.Equal(new ItemStack("iron_sword", 1, TestLoot.MagicSword()), inv2[2]);
        Assert.Equal(new ItemStack("bread", 4), inv2[3]);
        Assert.Equal(new ItemStack("gambeson", 1, Rare), eq2.GetStack(EquipSlot.Body));
        Assert.Equal(new ItemStack("rusty_sword", 1), eq2.GetStack(EquipSlot.MainHand));

        WorldState w2 = WorldState.FromSave(back.Area, back.World, back.Objects);
        Assert.Equal(world.Area("village").GroundItems, w2.Area("village").GroundItems);

        // Stats after loading match stats before saving.
        StatBlock before = BaseStats.Default.ToBlock(), after = BaseStats.Default.ToBlock();
        eq.ApplyTo(before);
        eq2.ApplyTo(after);
        foreach (StatId id in StatBlock.All) Assert.Equal(before.Get(id), after.Get(id), 4);
    }

    [Fact]
    public void AV6Save_LoadsWithEveryItemCommon()
    {
        const string v6 = """
        { "version": 6, "area": "village", "trackedQuest": "q",
          "player": { "x": 1, "y": 2, "health": 50,
            "inventory": [ { "slot": 0, "id": "iron_sword", "count": 1 }, { "slot": 1, "id": "bread", "count": 3 } ],
            "equipment": { "Body": "gambeson" } },
          "world": { "village": { "visited": true, "groundItems": [ { "id": "rusty_sword", "count": 1, "x": 3, "y": 4 } ] } } }
        """;
        Assert.True(SaveSerializer.TryFromJson(v6, out SaveGameData? d, out string err), err);
        List<string> notes = SaveSerializer.Migrate(d!, "village", _ => true);
        Assert.Contains(notes, n => n.Contains("v7") && n.Contains("Common"));
        Assert.Equal(SaveSerializer.CurrentVersion, d!.Version); // v7 (loot pass), then v8 (hunger)
        Assert.Equal("q", d.TrackedQuest);

        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(6, c);
        var eq = new Equipment(c);
        Assert.Empty(SaveSerializer.RestoreLoadout(d.Player, inv, eq));
        Assert.Equal(new ItemStack("iron_sword", 1), inv[0]);
        Assert.Equal(new ItemStack("bread", 3), inv[1]);
        Assert.Equal(new ItemStack("gambeson", 1), eq.GetStack(EquipSlot.Body));
        WorldState w = WorldState.FromSave(d.Area, d.World);
        Assert.Equal(new[] { new GroundItem("rusty_sword", 1, 3, 4) }, w.Area("village").GroundItems);
        Assert.Equal("common", TestLoot.Rules().RarityOf(inv[0]!.Value.Roll)!.Id);
    }

    [Fact]
    public void BrokenRolls_AreRepaired_WithWarnings()
    {
        var p = new PlayerSaveData
        {
            Inventory =
            {
                new SlotSaveData
                {
                    Slot = 1, Id = "iron_sword", Count = 1,
                    Roll = new ItemRollSaveData
                    {
                        Rarity = "magic",
                        Affixes =
                        {
                            new AffixSaveData { Id = "keen", Stat = "Damage", Kind = "Flat", Value = 2 },
                            new AffixSaveData { Id = "old", Stat = "Luck", Kind = "Flat", Value = 1 },
                            new AffixSaveData { Id = "nan", Stat = "Armor", Kind = "Flat", Value = float.NaN },
                        },
                    },
                },
                new SlotSaveData { Slot = 2, Id = "bread", Count = 2, Roll = new ItemRollSaveData { Rarity = "rare" } },
                new SlotSaveData { Slot = 3, Id = "rusty_sword", Count = 1, Roll = new ItemRollSaveData { Rarity = "" } },
            },
            Equipment = { ["MainHand"] = "gambeson" },
            EquipmentRolls = { ["MainHand"] = new ItemRollSaveData { Rarity = "magic" } },
        };
        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(6, c);
        var eq = new Equipment(c);
        List<string> warnings = SaveSerializer.RestoreLoadout(p, inv, eq);
        Assert.Equal(new ItemStack("gambeson", 1, new ItemRoll("magic")), inv[0]); // wrong slot: moved to the bag, roll kept
        Assert.Equal(new ItemStack("iron_sword", 1, new ItemRoll("magic", new[] { new RolledAffix("keen", StatId.Damage, ModifierKind.Flat, 2) })), inv[1]);
        Assert.Equal(new ItemStack("bread", 2), inv[2]);       // food can't carry a roll
        Assert.Equal(new ItemStack("rusty_sword", 1), inv[3]); // a roll without a tier is a plain item
        Assert.Contains(warnings, w => w.Contains("'old'"));
        Assert.Contains(warnings, w => w.Contains("'nan'"));
        Assert.Contains(warnings, w => w.Contains("bread") && w.Contains("roll"));
        Assert.Contains(warnings, w => w.Contains("rusty_sword") && w.Contains("plain"));
    }
}

/// <summary>Reads shipped StatsData and loot-rule resources without Godot, mirroring the Data classes' defaults.</summary>
internal static class ShippedStats
{
    public static float F(Dictionary<string, string> props, string key, float fallback) =>
        props.TryGetValue(key, out string? v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;

    public static BaseStats Read(string path)
    {
        Tres t = Tres.Read(path);
        Assert.Contains("script_class=\"StatsData\"", RepoFiles.Read(path));
        BaseStats d = BaseStats.Default;
        return new BaseStats(F(t.Main, "MaxHealth", d.MaxHealth), F(t.Main, "Damage", d.Damage), F(t.Main, "Armor", d.Armor),
            F(t.Main, "MoveSpeed", d.MoveSpeed));
    }

    public static LootRules LootRules()
    {
        Tres rules = Tres.Read("resources/loot/loot_rules.tres");
        // ExtIds also returns the typed array's script (Array[ExtResource("2_rarity")]), so keep only .tres entries.
        var tiers = Tres.ExtIds(rules.Main, "Rarities").Select(id => rules.Ext[id]).Where(p => p.EndsWith(".tres")).Select(Tres.Read).Select(r => new RarityDef(
            Tres.Str(r.Main, "Id"), Tres.Str(r.Main, "DisplayName"), Tres.Int(r.Main, "MinAffixes", 0), Tres.Int(r.Main, "MaxAffixes", 0),
            F(r.Main, "Weight", 1))).ToList();
        var affixes = Tres.ExtIds(rules.Main, "Affixes").Select(id => rules.Ext[id]).Where(p => p.EndsWith(".tres")).Select(Tres.Read).Select(a => new AffixDef(
            Tres.Str(a.Main, "Id"), Tres.Str(a.Main, "DisplayName"), (StatId)Tres.Int(a.Main, "Stat", 1), (ModifierKind)Tres.Int(a.Main, "Kind", 0),
            F(a.Main, "MinValue", 1), F(a.Main, "MaxValue", 3), F(a.Main, "Step", 1), F(a.Main, "Weight", 1),
            SlotsFromFlags(Tres.Int(a.Main, "Slots", 0)))).ToList();
        return new LootRules(tiers, affixes);
    }

    /// <summary>Same as AffixData.SlotsFromFlags (bit 0 = MainHand ... bit 5 = Feet).</summary>
    private static List<EquipSlot> SlotsFromFlags(int flags) =>
        Enumerable.Range(0, 6).Where(b => (flags & (1 << b)) != 0).Select(b => (EquipSlot)(b + 1)).ToList();
}
