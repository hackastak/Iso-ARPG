using System.Linq;
using System.Numerics;
using Game.Core;
using Xunit;

namespace Game.Core.Tests;

public class MapLegendTests
{
    [Fact]
    public void Parse_FloorsWallsPropsAndObjects()
    {
        var m = MapData.Parse(
            "hhhhh\n" +
            "h,:;w\n" +
            "h=tCC\n" +
            "hfPCC\n");
        Assert.Equal(CellKind.Wall, m.GetCell(0, 0));
        Assert.Equal(CellKind.Floor, m.GetCell(1, 1));
        Assert.Equal(CellKind.Floor, m.GetCell(2, 1));
        Assert.Equal(CellKind.Floor, m.GetCell(3, 1));
        Assert.Equal(CellKind.Wall, m.GetCell(4, 1));
        Assert.Equal(CellKind.Floor, m.GetCell(1, 2));
        Assert.Equal(new MapProp('t', 2, 2), Assert.Single(m.Props));
        Assert.Equal(CellKind.Object, m.GetCell(3, 2));
        Assert.Equal(new MapObject('C', 3, 2, 2, 2), Assert.Single(m.Objects));
        Assert.Equal(CellKind.Wall, m.GetCell(1, 3));
        Assert.Equal((2, 3), m.PlayerStart);
        Assert.Equal('C', m.GlyphAt(4, 3));
        Assert.Equal(' ', m.GlyphAt(-1, 0));
    }

    [Fact]
    public void ObjectCells_BlockWalkingAndSight_ButAreNotWalls()
    {
        var m = MapData.Parse("....\n.OO.\n....\n");
        Assert.False(m.IsWalkable(1, 1));
        Assert.False(m.IsWall(1, 1));
        Assert.True(m.PointBlocked(MapData.CellToWorld(2, 1)));
        Assert.True(m.SegmentBlocked(MapData.CellToWorld(0, 1), MapData.CellToWorld(3, 1)));
        Assert.Equal(new MapObject('O', 1, 1, 2, 1), Assert.Single(m.Objects));
    }

    [Fact]
    public void Objects_GroupIntoRectangles()
    {
        // An L shape becomes two rectangles; different letters never merge.
        var m = MapData.Parse("CCS\nC.S\n");
        Assert.Equal(3, m.Objects.Count);
        Assert.Contains(new MapObject('C', 0, 0, 2, 1), m.Objects);
        Assert.Contains(new MapObject('S', 2, 0, 1, 2), m.Objects);
        Assert.Contains(new MapObject('C', 0, 1, 1, 1), m.Objects);
    }

    [Fact]
    public void Legend_ReservedLettersAndUnknowns()
    {
        Assert.True(MapLegend.IsProp('o'));
        Assert.False(MapLegend.IsProp('e'));
        Assert.False(MapLegend.IsProp('f'));
        Assert.True(MapLegend.IsWall('h'));
        Assert.True(MapLegend.IsObject('C'));
        Assert.False(MapLegend.IsObject('P'));
        Assert.Throws<FormatException>(() => MapData.Parse(".?."));
        Assert.Throws<FormatException>(() => MapData.Parse(".0.")); // 1-9 are exit markers, 0 is not
    }

    [Fact]
    public void FloorGlyphAt_InfersTheFloorUnderThingsFromNeighbours()
    {
        var m = MapData.Parse(
            ".,.\n" +
            ",b,\n" +
            "._.\n");
        Assert.Equal(',', m.FloorGlyphAt(1, 1)); // barrel on dirt: 3 of 4 neighbours are dirt
        Assert.Equal('.', m.FloorGlyphAt(0, 0));
        Assert.Equal('\0', m.FloorGlyphAt(1, 2)); // void
        Assert.Equal('.', MapData.Parse("#").FloorGlyphAt(0, 0)); // nothing around: default grass
        // Ties go to the first of N, E, S, W.
        Assert.Equal(':', MapData.Parse(".:.\n,x;\n.=.\n").FloorGlyphAt(1, 1));
    }

    [Fact]
    public void JoinMask_UsesGridwrightBits()
    {
        var m = MapData.Parse(
            ".f.\n" +
            "hfw\n" +
            ".#.\n");
        // centre (1,1): up (y-1) = 1, right (x+1) = 2, down (y+1) = 4, left (x-1) = 8
        Assert.Equal(15, m.JoinMask(1, 1));
        Assert.Equal(4, m.JoinMask(1, 0));
        Assert.Equal(2, m.JoinMask(0, 1));
        Assert.Equal(0, m.JoinMask(0, 0)); // not a wall
    }

    [Fact]
    public void ObjectCenterAndFootprint()
    {
        var o = new MapObject('C', 3, 2, 2, 2);
        // Middle of a 2x2 = the corner the four cells share = back corner of the front cell (4,3).
        Assert.Equal(MapData.CellToWorld(4, 3) - new Vector2(0, 16), MapData.ObjectCenter(o));
        Assert.Equal(MapData.CellToWorld(5, 5), MapData.ObjectCenter(new MapObject('O', 5, 5, 1, 1)));
        Vector2[] f = MapData.ObjectFootprint(o);
        Assert.Equal(MapData.CellDiamond(3, 2)[0], f[0]); // top
        Assert.Equal(MapData.CellDiamond(4, 2)[1], f[1]); // right
        Assert.Equal(MapData.CellDiamond(4, 3)[2], f[2]); // bottom
        Assert.Equal(MapData.CellDiamond(3, 3)[3], f[3]); // left
    }

    [Fact]
    public void ShippedTestMap_IsPlayableAndEverySpawnIsReachable()
    {
        var m = MapData.Parse(RepoFiles.Read("data/maps/test_map.txt"));
        Assert.Equal(30, m.Width);
        Assert.Equal(30, m.Height);
        Assert.NotNull(m.PlayerStart);
        Assert.Equal(7, m.EnemySpawns.Count);
        Assert.Equal(new[] { (29, 15), (29, 16) }, m.ExitCells('1')); // the east road leaves the village
        AssertClosedAndConnected(m, m.PlayerStart!.Value);

        // Large objects have the footprints of their Gridwright sprites.
        var sizes = new Dictionary<char, (int, int)> { ['C'] = (2, 2), ['S'] = (2, 2), ['L'] = (2, 2), ['M'] = (2, 1), ['O'] = (1, 1), ['B'] = (2, 1), ['U'] = (1, 1) };
        Assert.NotEmpty(m.Objects);
        foreach (MapObject o in m.Objects) Assert.Equal(sizes[o.Kind], (o.Width, o.Height));
    }

    [Fact]
    public void ShippedEastMeadow_IsPlayableAndConnected()
    {
        var m = MapData.Parse(RepoFiles.Read("data/maps/east_meadow.txt"));
        Assert.Equal(new[] { '1' }, m.ExitMarkers);
        Assert.NotEmpty(m.EnemySpawns);
        (int X, int Y) arrive = Game.Core.World.AreaTransitions.ArrivalCell(m, '1')!.Value;
        AssertClosedAndConnected(m, arrive);
        foreach (MapObject o in m.Objects) Assert.Equal(('D', 2, 2), (o.Kind, o.Width, o.Height));
    }

    /// <summary>The border is wall or water except exit markers, and from <paramref name="start"/> every enemy and exit is reachable.</summary>
    private static void AssertClosedAndConnected(MapData m, (int X, int Y) start)
    {
        for (int x = 0; x < m.Width; x++)
        for (int y = 0; y < m.Height; y++)
        {
            if (x != 0 && y != 0 && x != m.Width - 1 && y != m.Height - 1) continue;
            Assert.True(m.GetCell(x, y) is CellKind.Wall or CellKind.Water || m.ExitAt(x, y) != null, $"border ({x},{y}) is open");
        }
        var seen = new bool[m.Width, m.Height];
        var q = new Queue<(int, int)>();
        q.Enqueue(start);
        seen[start.X, start.Y] = true;
        while (q.Count > 0)
        {
            (int x, int y) = q.Dequeue();
            foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy;
                if (!m.InBounds(nx, ny) || seen[nx, ny] || !m.IsWalkable(nx, ny)) continue;
                seen[nx, ny] = true;
                q.Enqueue((nx, ny));
            }
        }
        foreach (MapSpawn e in m.EnemySpawns) Assert.True(seen[e.X, e.Y], $"enemy at ({e.X},{e.Y}) unreachable");
        foreach (char marker in m.ExitMarkers)
            Assert.True(m.ExitCells(marker).Any(c => seen[c.X, c.Y]), $"exit {marker} unreachable");
    }
}
