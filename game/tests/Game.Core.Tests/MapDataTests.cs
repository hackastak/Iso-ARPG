using System.Numerics;
using Game.Core;
using Xunit;

namespace Game.Core.Tests;

public class MapDataTests
{
    private const string Sample = "####\n#P.#\n#o.#\n####\n";

    [Fact]
    public void Parse_ReadsSizeCellsPropsAndStart()
    {
        var m = MapData.Parse(Sample);
        Assert.Equal(4, m.Width);
        Assert.Equal(4, m.Height);
        Assert.Equal(CellKind.Wall, m.GetCell(0, 0));
        Assert.Equal(CellKind.Floor, m.GetCell(1, 1));
        Assert.Equal((1, 1), m.PlayerStart);
        Assert.Single(m.Props);
        Assert.Equal(new MapProp('o', 1, 2), m.Props[0]);
        Assert.True(m.HasProp(1, 2));
        Assert.Equal(CellKind.Floor, m.GetCell(1, 2)); // prop sits on floor
        Assert.False(m.IsWalkable(1, 2));              // ...but blocks walking
        Assert.True(m.IsWalkable(2, 1));
    }

    [Fact]
    public void Parse_HandlesCrLfAndRaggedRows()
    {
        var m = MapData.Parse("###\r\n#.\r\n");
        Assert.Equal(3, m.Width);
        Assert.Equal(2, m.Height);
        Assert.Equal(CellKind.Void, m.GetCell(2, 1));
    }

    [Fact]
    public void Parse_RejectsBadInput()
    {
        Assert.Throws<ArgumentException>(() => MapData.Parse(""));
        Assert.Throws<FormatException>(() => MapData.Parse("#?#"));
    }

    [Fact]
    public void GetCell_OutOfBoundsIsVoid()
    {
        var m = MapData.Parse(Sample);
        Assert.Equal(CellKind.Void, m.GetCell(-1, 0));
        Assert.Equal(CellKind.Void, m.GetCell(0, 99));
        Assert.False(m.IsWall(-1, -1));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 3)]
    [InlineData(29, 29)]
    [InlineData(0, 12)]
    public void CellToWorld_RoundTripsThroughWorldToCell(int x, int y)
    {
        Vector2 w = MapData.CellToWorld(x, y);
        Assert.Equal((x, y), MapData.WorldToCell(w));
        // Anywhere well inside the diamond still resolves to the same cell.
        Assert.Equal((x, y), MapData.WorldToCell(w + new Vector2(10, 3)));
        Assert.Equal((x, y), MapData.WorldToCell(w + new Vector2(-10, -3)));
    }

    [Fact]
    public void CellToWorld_MatchesGodotIsoDiamondDown()
    {
        // Godot TileMapLayer.MapToLocal for 64x32 diamond-down: ((x - y) * 32, (x + y) * 16).
        Assert.Equal(new Vector2(32, 16), MapData.CellToWorld(1, 0));
        Assert.Equal(new Vector2(-32, 16), MapData.CellToWorld(0, 1));
        Assert.Equal(new Vector2(0, 32), MapData.CellToWorld(1, 1));
    }

    [Fact]
    public void FloorVariant_IsDeterministicAndInRange()
    {
        var seen = new HashSet<int>();
        for (int x = 0; x < 20; x++)
        for (int y = 0; y < 20; y++)
        {
            int v = MapData.FloorVariant(x, y, 4);
            Assert.InRange(v, 0, 3);
            Assert.Equal(v, MapData.FloorVariant(x, y, 4));
            seen.Add(v);
        }
        Assert.Equal(4, seen.Count);
        Assert.Equal(0, MapData.FloorVariant(3, 4, 1));
    }

    [Fact]
    public void CellDiamond_IsTileSized()
    {
        Vector2[] d = MapData.CellDiamond(2, 2);
        Vector2 c = MapData.CellToWorld(2, 2);
        Assert.Equal(c + new Vector2(0, -16), d[0]);
        Assert.Equal(c + new Vector2(32, 0), d[1]);
        Assert.Equal(c + new Vector2(0, 16), d[2]);
        Assert.Equal(c + new Vector2(-32, 0), d[3]);
    }

    [Fact]
    public void WorldBounds_ContainsEveryCellDiamond()
    {
        var m = MapData.Parse(new string('.', 7) + "\n" + new string('.', 7) + "\n" + new string('.', 7));
        (Vector2 min, Vector2 max) = m.WorldBounds();
        for (int x = 0; x < m.Width; x++)
        for (int y = 0; y < m.Height; y++)
            foreach (Vector2 p in MapData.CellDiamond(x, y))
            {
                Assert.True(p.X >= min.X - 0.01f && p.X <= max.X + 0.01f);
                Assert.True(p.Y >= min.Y - 0.01f && p.Y <= max.Y + 0.01f);
            }
    }

    [Fact]
    public void SegmentBlocked_DetectsWallsAndProps()
    {
        // Row y=1 has a wall at x=3; a prop sits at (1,3).
        var m = MapData.Parse(
            ".....\n" +
            "...#.\n" +
            ".....\n" +
            ".o...\n" +
            ".....\n");
        Vector2 a = MapData.CellToWorld(0, 1), b = MapData.CellToWorld(4, 1);
        Assert.True(m.SegmentBlocked(a, b));                                   // runs through the wall
        Assert.False(m.SegmentBlocked(a, MapData.CellToWorld(2, 1)));          // stops before it
        Assert.True(m.SegmentBlocked(MapData.CellToWorld(0, 3), MapData.CellToWorld(2, 3))); // hits the prop
        Assert.False(m.SegmentBlocked(MapData.CellToWorld(0, 4), MapData.CellToWorld(4, 4)));
        Assert.True(m.SegmentBlocked(a, MapData.CellToWorld(-3, 1)));          // leaves the map
    }
}

public class MapSpawnTests
{
    [Fact]
    public void Parse_ReadsEnemySpawnsAsWalkableFloor()
    {
        var m = MapData.Parse("#####\n#Pe.#\n#.oe#\n#####\n");
        Assert.Equal(2, m.EnemySpawns.Count);
        Assert.Equal(new MapSpawn('e', 2, 1), m.EnemySpawns[0]);
        Assert.Equal(new MapSpawn('e', 3, 2), m.EnemySpawns[1]);
        Assert.Equal(CellKind.Floor, m.GetCell(2, 1));
        Assert.True(m.IsWalkable(2, 1));
        Assert.Single(m.Props);
        Assert.Equal((1, 1), m.PlayerStart);
    }

    [Fact]
    public void Parse_MapsWithoutSpawnsStillWork()
    {
        var m = MapData.Parse("####\n#P.#\n#o.#\n####\n");
        Assert.Empty(m.EnemySpawns);
        // The legend is case-sensitive: 'E' is a large object (mine entrance), not an enemy spawn.
        var upper = MapData.Parse("#E#");
        Assert.Empty(upper.EnemySpawns);
        Assert.Equal('E', Assert.Single(upper.Objects).Kind);
    }
}
