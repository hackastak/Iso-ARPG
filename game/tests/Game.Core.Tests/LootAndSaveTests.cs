using Game.Core.Items;
using Game.Core.Save;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Returns the given floats in order; NextInt returns the minimum unless told otherwise.</summary>
internal sealed class ScriptedRandom : IRandomSource
{
    private readonly Queue<float> _floats;
    public int IntOffset { get; set; }
    public ScriptedRandom(params float[] floats) => _floats = new Queue<float>(floats);
    public float NextFloat() => _floats.Dequeue();
    public int NextInt(int min, int max) => Math.Min(max, min + IntOffset);
}

public class LootTableTests
{
    private static LootTable Table() => new(new[]
    {
        new LootEntry("bread", 2, 1, 3),   // [2, 4) after nothing
        new LootEntry("rusty_sword", 1),   // [4, 5)
        new LootEntry("unused", 0),
    }, rolls: 1, nothingWeight: 2);        // [0, 2) = nothing; total 5

    [Theory]
    [InlineData(0.0f, null)]
    [InlineData(0.39f, null)]
    [InlineData(0.4f, "bread")]
    [InlineData(0.79f, "bread")]
    [InlineData(0.8f, "rusty_sword")]
    [InlineData(0.9999f, "rusty_sword")]
    public void Roll_PicksByWeight(float r, string? expected)
    {
        List<ItemStack> drops = Table().Roll(new ScriptedRandom(r));
        if (expected == null) Assert.Empty(drops);
        else Assert.Equal(expected, Assert.Single(drops).ItemId);
    }

    [Fact]
    public void Roll_UsesCountRange_AndMergesRepeats()
    {
        var t = new LootTable(new[] { new LootEntry("bread", 1, 1, 3) }, rolls: 3);
        List<ItemStack> drops = t.Roll(new ScriptedRandom(0.1f, 0.5f, 0.9f) { IntOffset = 1 });
        Assert.Equal(new ItemStack("bread", 6), Assert.Single(drops));
    }

    [Fact]
    public void Constructor_SanitisesEntries()
    {
        var t = new LootTable(new[] { new LootEntry("x", -3, 0, -1) }, rolls: -2, nothingWeight: float.NaN);
        Assert.Equal(new LootEntry("x", 0, 1, 1), t.Entries[0]);
        Assert.Equal(0, t.Rolls);
        Assert.Equal(0, t.NothingWeight);
        Assert.Empty(t.Roll(new ScriptedRandom()));
        Assert.Throws<ArgumentException>(() => new LootTable(new[] { new LootEntry("", 1) }));
    }

    [Fact]
    public void ChancePerRoll_IsWeightOverTotal()
    {
        Assert.Equal(0.4f, Table().ChancePerRoll("bread"), 4);
        Assert.Equal(0f, Table().ChancePerRoll("unused"), 4);
    }

    [Fact]
    public void SeededRandom_IsReproducible_AndInRange()
    {
        var t = new LootTable(new[] { new LootEntry("bread", 1, 1, 5), new LootEntry("firewood", 1, 2, 2) }, rolls: 4, nothingWeight: 1);
        string a = string.Join(",", t.Roll(new SeededRandom(42)));
        string b = string.Join(",", t.Roll(new SeededRandom(42)));
        Assert.Equal(a, b);
        var rng = new SeededRandom(7);
        for (int i = 0; i < 200; i++)
        {
            float f = rng.NextFloat();
            Assert.InRange(f, 0f, 0.99999994f);
            Assert.InRange(rng.NextInt(2, 4), 2, 4);
        }
        Assert.Equal(3, rng.NextInt(3, 3));
    }
}

public class SaveSerializerTests
{
    private static (Inventory inv, Equipment eq) Loadout()
    {
        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(6, c);
        var eq = new Equipment(c);
        inv.SetSlot(0, new ItemStack("bread", 3));
        inv.SetSlot(4, new ItemStack("rusty_sword", 1));
        eq.Equip("gambeson");
        return (inv, eq);
    }

    [Fact]
    public void RoundTrip_PreservesPlayerAndLoadout()
    {
        (Inventory inv, Equipment eq) = Loadout();
        var save = new SaveGameData { Level = "res://scenes/levels/TestLevel.tscn", SavedAtUtc = "2026-12-02T21:00:00Z" };
        SaveSerializer.CaptureLoadout(inv, eq, save.Player);
        save.Player.X = 12.5f;
        save.Player.Y = -40;
        save.Player.Health = 77;

        string json = SaveSerializer.ToJson(save);
        Assert.Contains($"\"version\": {SaveSerializer.CurrentVersion}", json);
        Assert.Contains("\"Body\": \"gambeson\"", json);

        Assert.True(SaveSerializer.TryFromJson(json, out SaveGameData? back, out string err), err);
        Assert.Equal(12.5f, back!.Player.X);
        Assert.Equal(77, back.Player.Health);

        ItemCatalog c = TestItems.Catalog();
        var inv2 = new Inventory(6, c);
        var eq2 = new Equipment(c);
        inv2.Add("firewood", 5); // must be replaced, not merged
        Assert.Empty(SaveSerializer.RestoreLoadout(back.Player, inv2, eq2));
        Assert.Equal(new ItemStack("bread", 3), inv2[0]);
        Assert.Equal(new ItemStack("rusty_sword", 1), inv2[4]);
        Assert.Equal(0, inv2.CountOf("firewood"));
        Assert.Equal("gambeson", eq2.Get(EquipSlot.Body));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("{\"version\": 99}")]
    [InlineData("{\"version\": 0}")]
    [InlineData("null")]
    public void TryFromJson_RejectsBrokenOrFutureSaves(string json)
    {
        Assert.False(SaveSerializer.TryFromJson(json, out SaveGameData? data, out string err));
        Assert.Null(data);
        Assert.NotEmpty(err);
    }

    [Fact]
    public void TryFromJson_FillsMissingSections()
    {
        Assert.True(SaveSerializer.TryFromJson("{\"version\":1, \"player\": {\"inventory\": null}}", out SaveGameData? d, out _));
        Assert.NotNull(d!.Player.Inventory);
        Assert.NotNull(d.Player.Equipment);
    }

    [Fact]
    public void Restore_SkipsUnknownAndRepairsBadEntries()
    {
        var saved = new PlayerSaveData
        {
            Inventory =
            {
                new SlotSaveData { Slot = 0, Id = "ghost_item", Count = 1 },
                new SlotSaveData { Slot = 1, Id = "bread", Count = 14 },      // over stack size
                new SlotSaveData { Slot = 99, Id = "firewood", Count = 2 },   // slot out of range
                new SlotSaveData { Slot = 2, Id = "firewood", Count = 0 },    // nothing
            },
            Equipment =
            {
                ["Head"] = "rusty_sword",   // wrong slot -> inventory
                ["Tail"] = "gambeson",      // unknown slot
                ["mainhand"] = "iron_sword", // case-insensitive
            },
        };
        ItemCatalog c = TestItems.Catalog();
        var inv = new Inventory(6, c);
        var eq = new Equipment(c);
        List<string> warnings = SaveSerializer.RestoreLoadout(saved, inv, eq);

        Assert.Equal(4, warnings.Count);
        Assert.Equal("iron_sword", eq.Get(EquipSlot.MainHand));
        Assert.Null(eq.Get(EquipSlot.Head));
        Assert.Equal(1, inv.CountOf("rusty_sword"));
        Assert.Equal(14, inv.CountOf("bread"));
        Assert.Equal(new ItemStack("bread", 10), inv[1]);
        Assert.Equal(2, inv.CountOf("firewood"));
        Assert.Equal(0, inv.CountOf("ghost_item"));
    }
}
