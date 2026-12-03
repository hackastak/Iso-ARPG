using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Core.Save;
using Game.Core.World;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Phase 5 first slice: areas, exits, transitions, per-area state and save v2.</summary>
public class WorldTests
{
    // Two tiny areas joined by marker 1 (west's east edge <-> east's west edge).
    private const string WestMap =
        "#####\n" +
        "#P..#\n" +
        "#..e1\n" +
        "#...1\n" +
        "#####";
    private const string EastMap =
        "#####\n" +
        "1...#\n" +
        "1.e.#\n" +
        "#####";

    private static readonly AreaDef West = new("west", "West", new[] { new AreaExitDef("east_gate", '1', "east", "west_gate") });
    private static readonly AreaDef East = new("east", "East", new[] { new AreaExitDef("west_gate", '1', "west", "east_gate") });

    private static MapData? Maps(AreaDef a) => a.Id switch { "west" => MapData.Parse(WestMap), "east" => MapData.Parse(EastMap), _ => null };

    // --- legend / map ------------------------------------------------------------------------------------------

    [Fact]
    public void ExitMarkers_AreWalkableFloorAndListed()
    {
        MapData m = MapData.Parse(WestMap);
        Assert.Equal(new[] { '1' }, m.ExitMarkers);
        Assert.Equal(new[] { (4, 2), (4, 3) }, m.ExitCells('1'));
        Assert.True(m.IsWalkable(4, 2));
        Assert.Equal('1', m.ExitAt(4, 3));
        Assert.Null(m.ExitAt(3, 3));
        Assert.Equal('1', m.ExitAt(MapData.CellToWorld(4, 2)));
        Assert.Empty(m.ExitCells('7'));
    }

    // --- transitions -------------------------------------------------------------------------------------------

    [Fact]
    public void ArrivalCell_IsTheInwardNeighbourOfTheMarker()
    {
        Assert.Equal((3, 2), AreaTransitions.ArrivalCell(MapData.Parse(WestMap), '1'));
        Assert.Equal((1, 1), AreaTransitions.ArrivalCell(MapData.Parse(EastMap), '1'));
        Assert.Null(AreaTransitions.ArrivalCell(MapData.Parse(WestMap), '2'));
    }

    [Fact]
    public void ArrivalCell_SkipsABoxedInMarkerCell()
    {
        // The middle '1' is walled in; the next one along has room.
        MapData m = MapData.Parse("#####\n1...#\n1####\n1...#\n#####");
        (int X, int Y)? c = AreaTransitions.ArrivalCell(m, '1');
        Assert.NotNull(c);
        Assert.True(m.IsWalkable(c!.Value.X, c.Value.Y));
        Assert.Null(m.ExitAt(c.Value.X, c.Value.Y));
    }

    [Fact]
    public void ExitTrigger_FiresOnlyAfterLeavingAllMarkers()
    {
        var t = new ExitTrigger();
        t.Reset();
        Assert.Null(t.Update('1'));   // arrived standing on a marker: no bounce
        Assert.Null(t.Update('1'));
        Assert.Null(t.Update(null));  // stepped off: armed
        Assert.True(t.Armed);
        Assert.Equal('1', t.Update('1'));
        Assert.Null(t.Update('1'));   // fires once
    }

    [Fact]
    public void Transition_RoundTripLandsOffTheMarkersAndWalksBack()
    {
        var world = new WorldDef("west", new[] { West, East });
        MapData west = MapData.Parse(WestMap), east = MapData.Parse(EastMap);

        // Walk onto west's exit, arrive in east next to its matching entrance.
        AreaExitDef exit = world.Find("west")!.ExitByMarker(west.ExitAt(4, 2)!.Value)!;
        Assert.Equal(("east", "west_gate"), (exit.TargetArea, exit.TargetExit));
        AreaExitDef entrance = world.Find(exit.TargetArea)!.ExitByName(exit.TargetExit)!;
        (int X, int Y) at = AreaTransitions.ArrivalCell(east, entrance.Marker)!.Value;
        Vector2 pos = MapData.CellToWorld(at.X, at.Y);
        Assert.Null(east.ExitAt(pos));
        Assert.True(east.EllipseFits(pos, MapData.FeetHalfWidth, MapData.FeetHalfHeight));

        // And its exit leads back to the one we came from.
        AreaExitDef back = world.Find("east")!.ExitByMarker(entrance.Marker)!;
        Assert.Equal(("west", "east_gate"), (back.TargetArea, back.TargetExit));
    }

    [Fact]
    public void SafePosition_KeepsAGoodSpotAndRepairsABadOne()
    {
        MapData west = MapData.Parse(WestMap);
        Vector2 good = MapData.CellToWorld(2, 2);
        Assert.Equal(good, AreaTransitions.SafePosition(west, good));
        Assert.Equal(MapData.CellToWorld(1, 1), AreaTransitions.SafePosition(west, MapData.CellToWorld(0, 0))); // in a wall
        Assert.Equal(MapData.CellToWorld(1, 1), AreaTransitions.SafePosition(west, null));
        // No 'P': the first walkable non-exit cell.
        Assert.Equal(MapData.CellToWorld(1, 1), AreaTransitions.SafePosition(MapData.Parse(EastMap), new Vector2(9999, 9999)));
    }

    // --- world data validation ---------------------------------------------------------------------------------

    [Fact]
    public void Validate_AcceptsATwoWayWorld()
        => Assert.Empty(WorldDef.Validate("west", new[] { West, East }, Maps));

    [Fact]
    public void Validate_ReportsBrokenLinks()
    {
        var oneWay = new AreaDef("east", "East", new[] { new AreaExitDef("west_gate", '1', "west", "nowhere") });
        var badMarker = new AreaDef("west", "West", new[] { new AreaExitDef("east_gate", '2', "east", "west_gate") });
        List<string> errs = WorldDef.Validate("north", new[] { badMarker, oneWay }, Maps);
        Assert.Contains(errs, e => e.Contains("Start area 'north'"));
        Assert.Contains(errs, e => e.Contains("west/east_gate: marker '2' is not in the map"));
        Assert.Contains(errs, e => e.Contains("map marker '1' has no exit"));
        Assert.Contains(errs, e => e.Contains("'west/nowhere' doesn't exist"));
    }

    /// <summary>The shipped world (resources/world) must be valid: every exit two-way, every marker in its map.</summary>
    [Fact]
    public void ShippedWorld_IsValid()
    {
        string world = RepoFiles.Read("resources/world/world.tres");
        string start = Regex.Match(world, "StartArea = \"([^\"]*)\"").Groups[1].Value;
        var areas = new List<AreaDef>();
        var maps = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(world, "path=\"res://(resources/world/areas/[^\"]+\\.tres)\""))
        {
            string text = RepoFiles.Read(m.Groups[1].Value);
            string id = Regex.Match(text, "\\nId = \"([^\"]*)\"").Groups[1].Value;
            string name = Regex.Match(text, "DisplayName = \"([^\"]*)\"").Groups[1].Value;
            maps[id] = Regex.Match(text, "MapPath = \"res://([^\"]*)\"").Groups[1].Value;
            var exits = Regex.Matches(text, "Name = \"([^\"]*)\"\\nMarker = \"(.)\"\\nTargetArea = \"([^\"]*)\"\\nTargetExit = \"([^\"]*)\"")
                .Select(x => new AreaExitDef(x.Groups[1].Value, x.Groups[2].Value[0], x.Groups[3].Value, x.Groups[4].Value))
                .ToList();
            areas.Add(new AreaDef(id, name, exits));
        }
        Assert.Equal("village", start);
        Assert.True(areas.Count >= 2, "at least two areas");
        Assert.All(areas, a => Assert.NotEmpty(a.Exits));
        Assert.Empty(WorldDef.Validate(start, areas, a => MapData.Parse(RepoFiles.Read(maps[a.Id]))));

        // The old test map is the start area, still with its player start.
        Assert.Equal("data/maps/test_map.txt", maps["village"]);
        Assert.NotNull(MapData.Parse(RepoFiles.Read(maps["village"])).PlayerStart);
    }

    // --- per-area state ----------------------------------------------------------------------------------------

    [Fact]
    public void AreaState_KeepsDefeatedEnemiesAndGroundItemsPerArea()
    {
        var w = new WorldState { CurrentArea = "west" };
        w.Area("west").MarkDefeated(AreaTransitions.SpawnKey(3, 2));
        w.Area("west").MarkDefeated("3,2"); // idempotent
        w.Area("east").SetGroundItems(new[] { new GroundItem("bread", 2, 10, 20), new GroundItem("", 1, 0, 0), new GroundItem("coin", 0, 0, 0) });

        Assert.True(w.Area("west").IsDefeated("3,2"));
        Assert.False(w.Area("east").IsDefeated("3,2"));
        Assert.Single(w.Area("west").DefeatedSpawns);
        Assert.Equal(new[] { new GroundItem("bread", 2, 10, 20) }, w.Area("east").GroundItems); // junk dropped
        Assert.Empty(w.Area("west").GroundItems);

        w.Area("east").SetGroundItems(Array.Empty<GroundItem>()); // picked everything up
        Assert.Empty(w.Area("east").GroundItems);
    }

    // --- save v2 -----------------------------------------------------------------------------------------------

    [Fact]
    public void SaveV2_RoundTripsAreaAndWorldState()
    {
        var w = new WorldState { CurrentArea = "east" };
        w.Area("west").Visited = true;
        w.Area("west").MarkDefeated("3,2");
        w.Area("west").MarkDefeated("1,1");
        w.Area("east").Visited = true;
        w.Area("east").SetGroundItems(new[] { new GroundItem("bread", 3, -12.5f, 40), new GroundItem("rusty_sword", 1, 7, 8) });

        var save = new SaveGameData { Area = "east", World = w.ToSave() };
        save.Player.X = 33;
        save.Player.Y = 44;
        string json = SaveSerializer.ToJson(save);
        Assert.Contains("\"version\": 2", json);
        Assert.Contains("\"area\": \"east\"", json);
        Assert.Contains("\"defeatedEnemies\"", json);

        Assert.True(SaveSerializer.TryFromJson(json, out SaveGameData? back, out string err), err);
        Assert.Empty(SaveSerializer.Migrate(back!, "west", id => id is "west" or "east"));
        WorldState w2 = WorldState.FromSave(back!.Area, back.World);
        Assert.Equal("east", w2.CurrentArea);
        Assert.Equal(new[] { "1,1", "3,2" }, w2.Area("west").DefeatedSpawns.OrderBy(k => k));
        Assert.Equal(w.Area("east").GroundItems, w2.Area("east").GroundItems);
        Assert.True(w2.Area("west").Visited);
        Assert.False(w2.Area("never_seen").Visited);
        Assert.Equal((33f, 44f), (back.Player.X, back.Player.Y));
    }

    [Fact]
    public void SaveV1_MigratesToTheStartAreaWithNoWorldState()
    {
        // A real v1 save (written before areas existed).
        const string v1 = """
        {
          "version": 1,
          "savedAtUtc": "2026-12-02T21:00:00.0000000Z",
          "level": "res://scenes/levels/TestLevel.tscn",
          "player": {
            "x": 480, "y": 496, "health": 61,
            "inventory": [ { "slot": 0, "id": "bread", "count": 2 } ],
            "equipment": { "Weapon": "rusty_sword" }
          }
        }
        """;
        Assert.True(SaveSerializer.TryFromJson(v1, out SaveGameData? d, out string err), err);
        Assert.Equal(1, d!.Version);
        Assert.Equal("", d.Area);
        Assert.Empty(d.World);

        List<string> notes = SaveSerializer.Migrate(d, "village", id => id == "village");
        Assert.NotEmpty(notes);
        Assert.Equal(SaveSerializer.CurrentVersion, d.Version);
        Assert.Equal("village", d.Area);
        Assert.Empty(d.World);
        Assert.Equal((480f, 496f, 61f), (d.Player.X, d.Player.Y, d.Player.Health)); // the start area is the old map
        Assert.Single(d.Player.Inventory);

        // Re-saving writes v2 and loads without further migration.
        Assert.True(SaveSerializer.TryFromJson(SaveSerializer.ToJson(d), out SaveGameData? again, out _));
        Assert.Empty(SaveSerializer.Migrate(again!, "village", id => id == "village"));
    }

    [Fact]
    public void Migrate_UnknownAreaFallsBackToTheStartWithNoPosition()
    {
        var d = new SaveGameData { Area = "deleted_area" };
        d.Player.X = 5;
        Assert.NotEmpty(SaveSerializer.Migrate(d, "village", id => id == "village"));
        Assert.Equal("village", d.Area);
        Assert.True(float.IsNaN(d.Player.X));
    }

    [Fact]
    public void TryFromJson_V2WithNullWorldIsRepaired()
    {
        Assert.True(SaveSerializer.TryFromJson("{\"version\":2, \"area\": null, \"world\": null}", out SaveGameData? d, out _));
        Assert.NotNull(d!.World);
        Assert.Equal("", d.Area);
        Assert.False(SaveSerializer.TryFromJson("{\"version\":3}", out _, out _));
    }
}
