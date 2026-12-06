using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Game.Core;
using Game.Core.World;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Seamless outdoor joins: layout, the combined map, loading neighbours, and saves across a join.</summary>
public class WorldLayoutTests
{
    // --- the shipped Village + East Meadow ---------------------------------------------------------------------

    private static (WorldLayout Layout, WorldDef World, Dictionary<string, MapData> Maps) Shipped()
    {
        (WorldDef world, _, Dictionary<string, MapData> maps, _) = ShippedWorld.Load();
        WorldLayout layout = WorldLayout.Build(world, maps, out List<string> errors);
        Assert.Empty(errors);
        return (layout, world, maps);
    }

    [Fact]
    public void Shipped_JoinIsSeamlessAndAligned()
    {
        (WorldLayout l, WorldDef w, Dictionary<string, MapData> maps) = Shipped();
        Assert.True(w.Find("village")!.ExitByName("east_road")!.Seamless);
        Assert.True(w.Find("east_meadow")!.ExitByName("west_road")!.Seamless);
        Assert.Equal((0, 0), l.Offset("village"));     // saves made before joins still line up
        Assert.Equal((29, 7), l.Offset("east_meadow")); // its west column is the Village's east wall
        Assert.Equal(l.ComponentOf("village"), l.ComponentOf("east_meadow"));
        Assert.Equal((51, 30), l.ComponentSize("village"));
        Assert.Equal(new[] { "village", "east_meadow" }, l.LoadSet("village"));
        Assert.Equal(new[] { "east_meadow", "village" }, l.LoadSet("east_meadow"));

        // The two exits' cells are the same world cells.
        var a = maps["village"].ExitCells('1').Select(c => l.ToWorldCell("village", c.X, c.Y));
        var b = maps["east_meadow"].ExitCells('1').Select(c => l.ToWorldCell("east_meadow", c.X, c.Y));
        Assert.Equal(a, b);
    }

    [Fact]
    public void Shipped_CombinedMapIsContinuousAcrossTheJoin()
    {
        (WorldLayout l, _, _) = Shipped();
        MapData m = l.Compose(l.LoadSet("village"));
        Assert.Equal((51, 30), (m.Width, m.Height));
        Assert.Equal(new[] { '2', '3', '4', '5' }, m.ExitMarkers.OrderBy(c => c)); // seamless markers are just road now; doors and the dock stay
        Assert.Null(m.PlayerStart);    // starts come from the area maps
        // The cobble road runs unbroken from the Village into the meadow, two cells wide.
        for (int x = 20; x <= 35; x++)
        for (int y = 15; y <= 16; y++)
        {
            Assert.True(m.IsWalkable(x, y), $"({x},{y}) blocked");
            Assert.Equal(':', m.FloorGlyphAt(x, y));
        }
        // Walls either side of the opening are one wall, not two.
        Assert.Equal('w', m.GlyphAt(29, 14));
        Assert.Equal('w', m.GlyphAt(29, 17));
        Assert.True(MapLegend.IsVoid(m.GlyphAt(30, 6))); // nothing above the meadow
        // Every prop, building and enemy of both maps is there exactly once.
        MapData[] outdoors = { Shipped().Maps["village"], Shipped().Maps["east_meadow"] };
        Assert.Equal(outdoors.Sum(x => x.Props.Count), m.Props.Count);
        Assert.Equal(outdoors.Sum(x => x.EnemySpawns.Count), m.EnemySpawns.Count);
        Assert.Equal(outdoors.Sum(x => x.Objects.Count), m.Objects.Count);
    }

    [Fact]
    public void Shipped_NoEdgeWallAtTheJoin_AndNoOpenEdges()
    {
        (WorldLayout l, _, _) = Shipped();
        MapData m = l.Compose(l.LoadSet("village"));
        // Both maps are walled all round, the opening included, so nothing needs an invisible edge.
        Assert.Empty(m.VoidEdges());
        // Only the Village loaded (e.g. the meadow out of range): its east opening now faces void and gets an edge.
        MapData alone = l.Compose(new[] { "village" });
        List<(Vector2 A, Vector2 B)> edges = alone.VoidEdges();
        Assert.Equal(2, edges.Count);
        Vector2 mid = (edges[0].A + edges[0].B) / 2;
        Assert.Equal((30, 15), MapData.WorldToCell(mid + new Vector2(8, 4))); // on the void side of (29,15)
    }

    [Fact]
    public void Shipped_UnionHasNoGapTrapsAndEveryEnemyIsReachable()
    {
        (WorldLayout l, _, Dictionary<string, MapData> maps) = Shipped();
        MapData m = l.Compose(l.LoadSet("village"));
        GapTests.AssertNoPocketsOrSlivers(m, maps["village"].PlayerStart!.Value);
    }

    /// <summary>
    /// Navigation emulation: the nav mesh is the floor minus blocked cells, shrunk by the 10 px agent radius. A 10 px
    /// circle that fits along the road can go from the Village start to every meadow spawn.
    /// </summary>
    [Fact]
    public void Shipped_AgentRadiusPathCrossesTheJoin()
    {
        (WorldLayout l, _, Dictionary<string, MapData> maps) = Shipped();
        MapData m = l.Compose(l.LoadSet("east_meadow"));
        const float r = 10f, step = 4f;
        (Vector2 min, Vector2 max) = m.WorldBounds();
        int cols = (int)((max.X - min.X) / step) + 1, rows = (int)((max.Y - min.Y) / step) + 1;
        Vector2 At(int i, int j) => new(min.X + i * step, min.Y + j * step);
        (int I, int J) Idx(Vector2 p) => ((int)Math.Round((p.X - min.X) / step), (int)Math.Round((p.Y - min.Y) / step));

        var seen = new bool[cols, rows];
        (int si, int sj) = Idx(MapData.CellToWorld(15, 15));
        var q = new Queue<(int, int)>();
        q.Enqueue((si, sj));
        seen[si, sj] = true;
        while (q.Count > 0)
        {
            (int i, int j) = q.Dequeue();
            foreach ((int di, int dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int ni = i + di, nj = j + dj;
                if (ni < 0 || nj < 0 || ni >= cols || nj >= rows || seen[ni, nj] || !m.EllipseFits(At(ni, nj), r, r, 12)) continue;
                seen[ni, nj] = true;
                q.Enqueue((ni, nj));
            }
        }
        foreach (MapSpawn s in maps["east_meadow"].EnemySpawns)
        {
            (int wx, int wy) = l.ToWorldCell("east_meadow", s.X, s.Y);
            (int i, int j) = Idx(MapData.CellToWorld(wx, wy));
            Assert.True(seen[i, j], $"meadow spawn ({s.X},{s.Y}) not reachable from the Village with a {r} px agent");
        }
    }

    [Fact]
    public void Shipped_LineOfSightCrossesTheJoin()
    {
        (WorldLayout l, _, _) = Shipped();
        MapData m = l.Compose(l.LoadSet("village"));
        Vector2 village = MapData.CellToWorld(26, 15), meadow = MapData.CellToWorld(33, 15);
        Assert.False(m.SegmentBlocked(village, meadow)); // an enemy on the meadow road sees the player on the Village road
        Assert.True(m.SegmentBlocked(MapData.CellToWorld(26, 12), MapData.CellToWorld(33, 12))); // through the wall: no
    }

    // --- current area and saves on either side of / on the join ------------------------------------------------

    [Fact]
    public void Shipped_CurrentAreaFollowsTheFeetWithHysteresisOnTheJoin()
    {
        (WorldLayout l, _, _) = Shipped();
        IReadOnlyList<string> loaded = l.LoadSet("village");
        Assert.Equal("village", l.AreaAt(28, 15, loaded, "village"));
        Assert.Equal("village", l.AreaAt(29, 15, loaded, "village"));         // on the shared cell: stays
        Assert.Equal("east_meadow", l.AreaAt(29, 15, loaded, "east_meadow")); // ...from either side
        Assert.Equal("east_meadow", l.AreaAt(30, 15, loaded, "village"));     // fully across: changes
        Assert.Equal("village", l.AreaAt(29, 15, loaded));                    // no preference: world order
        Assert.Null(l.AreaAt(40, 2, loaded));                                 // void
        Assert.Null(l.AreaAt(35, 15, new[] { "village" }));                   // meadow not loaded
    }

    [Theory]
    [InlineData(26, 15, "village")]     // in the Village
    [InlineData(29, 16, "village")]     // on the join, walked in from the Village
    [InlineData(29, 16, "east_meadow")] // on the join, walked in from the meadow
    [InlineData(33, 16, "east_meadow")] // in the meadow
    public void Shipped_SaveAndLoadPutThePlayerBackOnTheSameSpot(int wx, int wy, string current)
    {
        (WorldLayout l, _, _) = Shipped();
        Vector2 world = MapData.CellToWorld(wx, wy) + new Vector2(3.5f, -1.25f);

        // Save: area-local position in the current area.
        var save = new Save.SaveGameData { Area = current };
        Vector2 local = l.ToLocal(current, world);
        (save.Player.X, save.Player.Y) = (local.X, local.Y);
        Assert.True(Save.SaveSerializer.TryFromJson(Save.SaveSerializer.ToJson(save), out Save.SaveGameData? back, out _));

        // Load: the saved area plus its neighbours are built; the player goes back to the same world spot,
        // which is in the saved area (or on its join) and on open ground.
        Vector2 again = l.ToWorld(back!.Area, new Vector2(back.Player.X, back.Player.Y));
        Assert.Equal(world, again);
        MapData m = l.Compose(l.LoadSet(back.Area));
        Assert.True(m.EllipseFits(again, MapData.FeetHalfWidth, MapData.FeetHalfHeight));
        Assert.Equal(current, l.AreaAt(again, l.LoadSet(back.Area), back.Area));
    }

    [Fact]
    public void Shipped_MeadowSpawnKeysStayAreaLocal()
    {
        // Per-area state (dead enemies, ground items) keeps area-local coordinates, so saves made with the hard swap
        // still match: the meadow's Bandit at its own (11,9) is world cell (40,16).
        (WorldLayout l, _, Dictionary<string, MapData> maps) = Shipped();
        Assert.Contains(maps["east_meadow"].EnemySpawns, s => (s.X, s.Y) == (11, 9));
        Assert.Equal((40, 16), l.ToWorldCell("east_meadow", 11, 9));
        Assert.Equal(MapData.CellToWorld(11, 9), l.ToLocal("east_meadow", MapData.CellToWorld(40, 16)));
    }

    // --- loading and unloading along a chain (A - B - C) -------------------------------------------------------

    private const string MapA = "####\n#P.1\n#..1\n####";
    private const string MapB = "######\n1....2\n1.e..2\n######";
    private const string MapC = "####\n1..#\n1.e#\n####";

    private static WorldLayout Chain(out List<string> errors, string? mapC = null, bool cSeamless = true)
    {
        var a = new AreaDef("a", "A", new[] { new AreaExitDef("e", '1', "b", "w", true) });
        var b = new AreaDef("b", "B", new[] { new AreaExitDef("w", '1', "a", "e", true), new AreaExitDef("e", '2', "c", "w", cSeamless) });
        var c = new AreaDef("c", "C", new[] { new AreaExitDef("w", '1', "b", "e", cSeamless) });
        var maps = new Dictionary<string, MapData> { ["a"] = MapData.Parse(MapA), ["b"] = MapData.Parse(MapB), ["c"] = MapData.Parse(mapC ?? MapC) };
        return WorldLayout.Build(new WorldDef("a", new[] { a, b, c }), maps, out errors);
    }

    [Fact]
    public void Chain_LoadSetsFollowThePlayerAndUnloadBehind()
    {
        WorldLayout l = Chain(out List<string> errors);
        Assert.Empty(errors);
        Assert.Equal(((0, 0), (3, 0), (8, 0)), (l.Offset("a"), l.Offset("b"), l.Offset("c")));
        Assert.Equal(new[] { "a", "b" }, l.LoadSet("a"));
        Assert.Equal(new[] { "b", "a", "c" }, l.LoadSet("b"));
        Assert.Equal(new[] { "c", "b" }, l.LoadSet("c"));

        // Walking a -> b -> c: entering c drops a; b's cells stay put the whole time.
        MapData ab = l.Compose(l.LoadSet("a")), abc = l.Compose(l.LoadSet("b")), bc = l.Compose(l.LoadSet("c"));
        Assert.Equal((12, 4), (abc.Width, abc.Height)); // one fixed grid for the component
        Assert.Equal((ab.Width, ab.Height), (bc.Width, bc.Height));
        Assert.True(ab.IsWalkable(1, 1) && !ab.IsWalkable(9, 1));   // c not loaded yet
        Assert.True(!bc.IsWalkable(1, 1) && bc.IsWalkable(9, 1));   // a unloaded
        Assert.Equal(2, abc.EnemySpawns.Count);
        Assert.Equal(new[] { new MapSpawn('e', 5, 2) }, ab.EnemySpawns); // b's enemy at the same world cell...
        Assert.Contains(new MapSpawn('e', 5, 2), bc.EnemySpawns);        // ...whichever side it's loaded from
        Assert.Equal(ab.GlyphAt(4, 1), bc.GlyphAt(4, 1));

        // With a unloaded, the walkable cell next to the a/b join faces void: an edge wall appears there only.
        Assert.NotEmpty(bc.VoidEdges());
        Assert.Empty(abc.VoidEdges());
    }

    [Fact]
    public void Chain_SwapLinkKeepsItsMarkerAndSplitsTheComponent()
    {
        WorldLayout l = Chain(out List<string> errors, cSeamless: false);
        Assert.Empty(errors);
        Assert.NotEqual(l.ComponentOf("b"), l.ComponentOf("c"));
        Assert.Equal(new[] { "b", "a" }, l.LoadSet("b"));
        MapData m = l.Compose(l.LoadSet("b"));
        Assert.Equal(new[] { '2' }, m.ExitMarkers); // walking onto it still swaps
        Assert.Throws<ArgumentException>(() => l.Compose(new[] { "b", "c" }));
    }

    [Fact]
    public void Layout_ReportsMisalignedOrDisagreeingJoins()
    {
        // c's markers are three tall, b's two: they can't line up.
        Chain(out List<string> shape, mapC: "####\n1..#\n1.e#\n1..#\n####");
        Assert.Contains(shape, e => e.Contains("don't line up"));

        // c's corner is a hedge where b's is a stone block: the overlapping column disagrees.
        Chain(out List<string> differ, mapC: "h###\n1..#\n1.e#\n####");
        Assert.Contains(differ, e => e.Contains("overlap but differ") && e.Contains("'#' vs 'h'"));

        // A barrel on the shared cells would be spawned twice: not allowed.
        var a = new AreaDef("a", "A", new[] { new AreaExitDef("e", '1', "b", "w", true) });
        var b = new AreaDef("b", "B", new[] { new AreaExitDef("w", '1', "a", "e", true) });
        var maps = new Dictionary<string, MapData> { ["a"] = MapData.Parse("###\n#.1\n#.b"), ["b"] = MapData.Parse("###\n1.#\nb.#") };
        WorldLayout.Build(new WorldDef("a", new[] { a, b }), maps, out List<string> prop);
        Assert.Contains(prop, e => e.Contains("only floor or wall may overlap"));
    }

    [Fact]
    public void Validate_SeamlessMustBeSetOnBothEnds()
    {
        var a = new AreaDef("a", "A", new[] { new AreaExitDef("e", '1', "b", "w", true) });
        var b = new AreaDef("b", "B", new[] { new AreaExitDef("w", '1', "a", "e", false) });
        List<string> errs = WorldDef.Validate("a", new[] { a, b }, x => MapData.Parse(x.Id == "a" ? MapA : "####\n1..#\n1..#\n####"));
        Assert.Contains(errs, e => e.Contains("seamless on one side"));
    }
}
