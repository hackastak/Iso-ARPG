using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Game.Core;
using Game.Core.Events;
using Game.Core.Interaction;
using Game.Core.Items;
using Game.Core.Save;
using Game.Core.World;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Chest loot, open-once world state (save v5), validation, interact priority with chests, and the shipped placements.</summary>
public class ChestTests
{
    private static ItemStack S(string id, int n = 1) => new(id, n);

    private static ChestDef Def(string id, IReadOnlyList<ItemStack>? fixedItems = null, LootTable? loot = null, string? key = null)
        => new(id, "Chest", fixedItems ?? new List<ItemStack>(), loot, key);

    [Fact]
    public void Contents_FixedItemsPlusLootTable_MergedById()
    {
        var table = new LootTable(new[] { new LootEntry("flint", 1, 2, 2) }, rolls: 1);
        var rng = new SeededRandom(1);
        List<ItemStack> got = ChestLoot.Contents(Def("c", new[] { S("bread", 2), S("flint", 1) }, table), rng);
        Assert.Equal(2, got.Count);
        Assert.Equal(S("bread", 2), got.First(s => s.ItemId == "bread"));
        Assert.Equal(S("flint", 3), got.First(s => s.ItemId == "flint")); // 1 fixed + 2 from the table
    }

    [Fact]
    public void Contents_NoLoot_IsJustTheFixedItems()
    {
        Assert.Equal(new[] { S("bread", 2) }, ChestLoot.Contents(Def("c", new[] { S("bread"), S("bread") }), new SeededRandom(0)));
        Assert.Empty(ChestLoot.Contents(Def("empty"), new SeededRandom(0)));
    }

    [Fact]
    public void TryOpen_IsOneShot_AndIsRememberedOnTheWorldState()
    {
        var w = new WorldState();
        Assert.False(w.IsOpened("village", "camp"));
        Assert.True(ChestRules.TryOpen(w, "village", "camp"));
        Assert.True(w.IsOpened("village", "camp"));
        Assert.False(ChestRules.TryOpen(w, "village", "camp")); // already open
        Assert.False(ChestRules.TryOpen(w, "", "camp"));
        Assert.False(ChestRules.TryOpen(w, "village", ""));
        Assert.False(w.IsOpened("harbor", "camp")); // a different area
        Assert.Equal("village/camp", WorldState.ObjectKey("village", "camp"));
        Assert.Equal("", WorldState.ObjectKey("", "camp"));
    }

    [Fact]
    public void SaveV4_MigratesToV5WithNoObjectsOpened_AndOpenedChestsRoundTrip()
    {
        const string v4 = """
        { "version": 4, "area": "village", "player": { "x": 1, "y": 2, "health": 50 },
          "flags": [ "met_smith" ], "quests": [ { "id": "q", "status": "active", "progress": [1] } ] }
        """;
        Assert.True(SaveSerializer.TryFromJson(v4, out SaveGameData? d, out string err), err);
        Assert.Empty(d!.Objects);
        List<string> notes = SaveSerializer.Migrate(d, "village", id => id is "village" or "harbor");
        Assert.Contains(notes, n => n.Contains("v5"));
        Assert.Equal(SaveSerializer.CurrentVersion, d.Version);
        Assert.Equal(new[] { "met_smith" }, d.Flags); // flags and quests survive
        Assert.Single(d.Quests);
        Assert.Empty(d.Objects);

        var w = new WorldState();
        ChestRules.TryOpen(w, "village", "village_camp_chest");
        ChestRules.TryOpen(w, "harbor", "harbor_chest");
        d.Objects = w.ObjectsToSave();
        Assert.True(d.Objects["village/village_camp_chest"].Opened);
        string json = SaveSerializer.ToJson(d);
        Assert.Contains($"\"version\": {SaveSerializer.CurrentVersion}", json);
        Assert.True(SaveSerializer.TryFromJson(json, out SaveGameData? back, out _));
        Assert.Empty(SaveSerializer.Migrate(back!, "village", id => id is "village" or "harbor"));
        WorldState w2 = WorldState.FromSave(back!.Area, back.World, back.Objects);
        Assert.True(w2.IsOpened("village", "village_camp_chest"));
        Assert.True(w2.IsOpened("harbor", "harbor_chest"));
        Assert.False(w2.IsOpened("cottage", "cottage_chest"));

        Assert.True(SaveSerializer.TryFromJson("{\"version\":5, \"area\": \"village\", \"objects\": null}", out SaveGameData? n5, out _));
        Assert.NotNull(n5!.Objects);
        // A leftover opened entry with a bad key is skipped on load.
        w2.LoadObjects(new Dictionary<string, ObjectSaveData> { [""] = new() { Opened = true }, ["noshard"] = new() { Opened = true } });
        Assert.False(w2.IsOpened("village", "village_camp_chest"));
    }

    [Fact]
    public void Validate_AcceptsGoodData_AndReportsBad()
    {
        MapData map = MapData.Parse("""
            #####
            #...#
            #.P.#
            #...#
            #####
            """);
        var chests = new[] { Def("camp", new[] { S("bread") }), Def("house", new[] { S("flint") }, key: "rusty_sword") };
        IReadOnlyDictionary<string, IReadOnlyList<ChestPlacement>> places =
            new Dictionary<string, IReadOnlyList<ChestPlacement>>
            {
                ["town"] = new[] { new ChestPlacement("camp", 1, 1), new ChestPlacement("house", 3, 3) },
            };
        MapData? MapOf(string id) => id == "town" ? map : null;
        Assert.Empty(ChestValidation.Validate(chests, places, id => id is "bread" or "flint" or "rusty_sword", MapOf));

        var bad = new[]
        {
            Def("", new[] { S("bread") }),
            Def("camp", new[] { S("bread") }),
            Def("camp", new[] { S("") }), // duplicate id
            Def("empty"),
            Def("baditems", new[] { S("ghost", 0), S("cake", 1) }, key: "nope"),
            Def("emptytable", loot: new LootTable(new LootEntry[0])),
        };
        var badPlaces = new Dictionary<string, IReadOnlyList<ChestPlacement>>
        {
            ["town"] = new[]
            {
                new ChestPlacement("ghost", 1, 1),
                new ChestPlacement("house", 1, 1), // same cell (house isn't in the list: unknown + duplicate cell)
                new ChestPlacement("camp", 0, 0),  // wall
                new ChestPlacement("camp", 2, 2),  // player start is not floor letter... P is not IsFloor? MapLegend.PlayerStart is not IsFloor
            },
        };
        var npcs = new Dictionary<string, IReadOnlyList<NpcPlacementRef>> { ["town"] = new[] { new NpcPlacementRef(3, 1) } };
        // place camp also on the NPC cell via an extra
        badPlaces["town"] = badPlaces["town"].Concat(new[] { new ChestPlacement("camp", 3, 1) }).ToList();
        string all = string.Join("\n", ChestValidation.Validate(bad, badPlaces, id => id is "bread" or "flint", MapOf, npcs));
        foreach (string expected in new[]
        {
            "A chest has no id.", "Duplicate chest id 'camp'.", "chest empty: no loot",
            "fixed item has no id.", "fixed item 'ghost' count 0 must be at least 1.",
            "fixed item 'ghost' doesn't exist.", "fixed item 'cake' doesn't exist.",
            "required item 'nope' doesn't exist", "loot table has no entries.",
            "chest 'ghost' at (1,1): unknown chest.", "chest 'house' at (1,1): unknown chest.",
            "the cell is not plain floor", "an NPC stands on the same cell",
        })
            Assert.Contains(expected, all);
    }

    [Fact]
    public void PickNearby_PrefersTheCloserOfAnNpcAndAChest()
    {
        var feet = new Vector2(0, 0);
        var options = new List<NearbyOption>
        {
            new(InteractTarget.Npc, 0, new Vector2(40, 0), 56f),
            new(InteractTarget.Chest, 0, new Vector2(20, 0), 56f),
        };
        NearbyOption? pick = InteractPriority.PickNearby(feet, options);
        Assert.Equal(InteractTarget.Chest, pick!.Value.Kind);
        Assert.Equal(InteractTarget.Pickup, InteractPriority.Choose(true, false, InteractTarget.Chest));
        Assert.Equal(InteractTarget.Door, InteractPriority.Choose(false, true, InteractTarget.Chest));
        Assert.Null(InteractPriority.PickNearby(feet, new List<NearbyOption> { new(InteractTarget.Chest, 0, new Vector2(100, 0), 56f) }));
    }

    [Fact]
    public void ShippedChests_AreValid_AndSitOnPlainFloor()
    {
        (List<ChestDef> chests, Dictionary<string, List<ChestPlacement>> places, Dictionary<string, List<NpcPlacementRef>> npcs) = ShippedChests.Load();
        (_, List<AreaDef> areas, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        var items = new HashSet<string>(System.IO.Directory.GetFiles(RepoFiles.GamePath("resources/items"), "*.tres")
            .Select(f => System.Text.RegularExpressions.Regex.Match(System.IO.File.ReadAllText(f), "\\nId = \"([^\"]*)\"").Groups[1].Value)
            .Where(id => id.Length > 0));
        Assert.Empty(ChestValidation.Validate(chests, places.ToDictionary(k => k.Key, k => (IReadOnlyList<ChestPlacement>)k.Value),
            items.Contains, id => maps.GetValueOrDefault(id),
            npcs.ToDictionary(k => k.Key, k => (IReadOnlyList<NpcPlacementRef>)k.Value)));

        Assert.Equal(4, chests.Count);
        Assert.Contains(chests, c => c.Id == "village_camp_chest");
        Assert.Contains(chests, c => c.Id == "east_meadow_chest");
        Assert.Contains(chests, c => c.Id == "harbor_chest");
        Assert.Contains(chests, c => c.Id == "cottage_chest");
        ChestPlacement village = Assert.Single(places["village"]);
        Assert.Equal(("village_camp_chest", 23, 4), (village.ChestId, village.X, village.Y));
        Assert.Equal(',', maps["village"].GlyphAt(23, 4)); // was a decorative 'j'; the openable chest replaced it
        Assert.DoesNotContain(maps["village"].Props, p => p.Kind == 'j');
        ChestPlacement meadow = Assert.Single(places["east_meadow"]);
        Assert.Equal((13, 14), (meadow.X, meadow.Y)); // next to the campfire / signpost
        ChestPlacement harbor = Assert.Single(places["harbor"]);
        Assert.Equal((13, 4), (harbor.X, harbor.Y));
        Assert.DoesNotContain(places["harbor"], p => p.X == 11 && p.Y == 3); // not on the Test Dockhand
        ChestPlacement cottage = Assert.Single(places["cottage"]);
        Assert.Equal((4, 2), (cottage.X, cottage.Y));
        foreach (string id in new[] { "village", "east_meadow", "harbor", "cottage" })
            Assert.Contains(areas, a => a.Id == id);

        ChestDef camp = chests.Single(c => c.Id == "village_camp_chest");
        Assert.NotNull(camp.Loot);
        Assert.All(camp.Loot!.Entries, e => Assert.Contains(e.ItemId, items));
        ChestDef home = chests.Single(c => c.Id == "cottage_chest");
        Assert.Equal(2, home.FixedItems.Single(s => s.ItemId == "bread").Count);
        Assert.Equal(1, home.FixedItems.Single(s => s.ItemId == "dried_meat").Count);
        Assert.Null(home.Loot);
        Assert.All(chests, c => Assert.True(string.IsNullOrEmpty(c.RequiredItemId))); // reserved, unused
    }

    [Fact]
    public void ShippedCottageChest_DropsItsFixedItems()
    {
        (List<ChestDef> chests, _, _) = ShippedChests.Load();
        ChestDef home = chests.Single(c => c.Id == "cottage_chest");
        List<ItemStack> loot = ChestLoot.Contents(home, new SeededRandom(0));
        Assert.Equal(new[] { S("bread", 2), S("dried_meat", 1) }, loot);
    }
}

/// <summary>Reads the shipped chests and their area placements without Godot, for tests.</summary>
internal static class ShippedChests
{
    public static (List<ChestDef> Chests, Dictionary<string, List<ChestPlacement>> Places, Dictionary<string, List<NpcPlacementRef>> Npcs) Load()
    {
        var chests = new List<ChestDef>();
        var byPath = new Dictionary<string, string>();
        foreach (string file in Files("resources/chests"))
        {
            ChestDef c = Chest(file);
            chests.Add(c);
            byPath[file] = c.Id;
        }
        var places = new Dictionary<string, List<ChestPlacement>>();
        var npcs = new Dictionary<string, List<NpcPlacementRef>>();
        foreach (string file in Files("resources/world/areas"))
        {
            Tres t = Tres.Read(file);
            string id = Tres.Str(t.Main, "Id");
            var clist = new List<ChestPlacement>();
            foreach (string sid in Tres.SubIds(t.Main, "Chests"))
            {
                Dictionary<string, string> p = t.Subs[sid];
                string chest = Tres.ExtIds(p, "Chest").Select(i => byPath.GetValueOrDefault(t.Ext[i], "")).FirstOrDefault() ?? "";
                clist.Add(new ChestPlacement(chest, Tres.Int(p, "CellX", 0), Tres.Int(p, "CellY", 0)));
            }
            if (clist.Count > 0) places[id] = clist;
            var nlist = new List<NpcPlacementRef>();
            foreach (string sid in Tres.SubIds(t.Main, "Npcs"))
            {
                Dictionary<string, string> p = t.Subs[sid];
                nlist.Add(new NpcPlacementRef(Tres.Int(p, "CellX", 0), Tres.Int(p, "CellY", 0)));
            }
            if (nlist.Count > 0) npcs[id] = nlist;
        }
        return (chests, places, npcs);
    }

    private static IEnumerable<string> Files(string dir) =>
        System.IO.Directory.GetFiles(RepoFiles.GamePath(dir), "*.tres").OrderBy(f => f, System.StringComparer.Ordinal)
            .Select(f => dir + "/" + System.IO.Path.GetFileName(f));

    private static ChestDef Chest(string path)
    {
        Tres t = Tres.Read(path);
        var fixedItems = new List<ItemStack>();
        var counts = new Dictionary<string, int>(System.StringComparer.Ordinal);
        foreach (string extId in Tres.ExtIds(t.Main, "Items"))
        {
            string itemPath = t.Ext[extId];
            string id = Tres.Str(Tres.Read(itemPath).Main, "Id");
            if (id.Length == 0) continue;
            counts[id] = counts.GetValueOrDefault(id) + 1;
        }
        foreach ((string id, int n) in counts) fixedItems.Add(new ItemStack(id, n));
        LootTable? table = null;
        foreach (string extId in Tres.ExtIds(t.Main, "Loot"))
            table = Loot(t.Ext[extId]);
        string? key = null;
        foreach (string extId in Tres.ExtIds(t.Main, "RequiredItem"))
            key = Tres.Str(Tres.Read(t.Ext[extId]).Main, "Id");
        return new ChestDef(Tres.Str(t.Main, "Id"), Tres.Str(t.Main, "DisplayName"), fixedItems, table, key);
    }

    private static LootTable Loot(string path)
    {
        Tres t = Tres.Read(path);
        var entries = new List<LootEntry>();
        foreach (string sid in Tres.SubIds(t.Main, "Entries"))
        {
            Dictionary<string, string> e = t.Subs[sid];
            string item = "";
            foreach (string extId in Tres.ExtIds(e, "Item"))
                item = Tres.Str(Tres.Read(t.Ext[extId]).Main, "Id");
            float w = 1f;
            if (e.TryGetValue("Weight", out string? ws)) float.TryParse(ws, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out w);
            entries.Add(new LootEntry(item, w, Tres.Int(e, "MinCount", 1), Tres.Int(e, "MaxCount", 1)));
        }
        return new LootTable(entries, Tres.Int(t.Main, "Rolls", 1),
            t.Main.TryGetValue("NothingWeight", out string? nw) && float.TryParse(nw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n) ? n : 0f);
    }
}
