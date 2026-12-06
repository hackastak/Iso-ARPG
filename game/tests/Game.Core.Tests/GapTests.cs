using System.Numerics;
using Game.Core;
using Xunit;

namespace Game.Core.Tests;

/// <summary>
/// Regression for "walked into a small gap between two props (barrel/crate by the fence, woodpile by the cabin) and got
/// stuck". Uses the same blocking model as navigation and line of sight (whole-cell diamonds) and the character's
/// feet ellipse (9 x 4.5 px).
/// </summary>
public class GapTests
{
    private const float Rx = MapData.FeetHalfWidth, Ry = MapData.FeetHalfHeight;

    [Fact]
    public void PropFootprint_IsTheWholeCellDiamond()
    {
        Vector2[] f = MapData.PropFootprint(3, 4);
        Vector2[] cell = MapData.CellDiamond(3, 4);
        for (int i = 0; i < 4; i++) Assert.Equal(cell[i], f[i]);
        Assert.True(MapData.Parse("..\n.o\n").PointBlocked(MapData.CellToWorld(1, 1) + new Vector2(30, 0)));
    }

    [Fact]
    public void AdjacentProps_LeaveNoEnterableSliver()
    {
        // The crate, barrel and fence of the map's west side, and the woodpile touching the cabin.
        var m = MapData.Parse(
            "......\n" +
            ".fc...\n" +
            ".fb...\n" +
            "..LLv.\n" +
            "..LL..\n");
        // Sweep every position near the props: if the feet fit there, it must be open ground, not a slot between them.
        for (float x = -200; x <= 200; x += 2)
        for (float y = 0; y <= 300; y += 2)
        {
            var p = new Vector2(x, y);
            if (!m.EllipseFits(p, Rx, Ry) || m.GetCell(MapData.WorldToCell(p).X, MapData.WorldToCell(p).Y) != CellKind.Floor) continue;
            Assert.True(m.FreeDirections(p, Rx - 1f, Ry - 0.5f, 12f) >= 3, $"dead-end sliver at {p}");
        }
    }

    [Theory]
    [InlineData("data/maps/test_map.txt")]
    [InlineData("data/maps/east_meadow.txt")]
    [InlineData("data/maps/harbor.txt")]
    [InlineData("data/maps/interiors/cottage.txt")]
    [InlineData("data/maps/interiors/stone_house.txt")]
    [InlineData("data/maps/interiors/log_cabin.txt")]
    public void ShippedMaps_HaveNoSealedPocketsAndNoDeadEndSlivers(string path)
    {
        var m = MapData.Parse(RepoFiles.Read(path));
        AssertNoPocketsOrSlivers(m, m.PlayerStart ?? Game.Core.World.AreaTransitions.ArrivalCell(m, '1')!.Value);
    }

    /// <summary>
    /// Everywhere the feet fit is reachable from <paramref name="startCell"/> (no sealed pockets), no reachable spot is
    /// a dead-end sliver, and every enemy spawn is reachable. Also used on the combined map of joined areas.
    /// </summary>
    internal static void AssertNoPocketsOrSlivers(MapData m, (int X, int Y) startCell)
    {
        (Vector2 min, Vector2 max) = m.WorldBounds();
        const float step = 6f;
        int cols = (int)((max.X - min.X) / step) + 1, rows = (int)((max.Y - min.Y) / step) + 1;
        Vector2 At(int i, int j) => new(min.X + i * step, min.Y + j * step);

        var fits = new bool[cols, rows];
        for (int i = 0; i < cols; i++)
        for (int j = 0; j < rows; j++)
            fits[i, j] = m.EllipseFits(At(i, j), Rx, Ry, 8);

        (int sx, int sy) = startCell;
        Vector2 start = MapData.CellToWorld(sx, sy);
        var seen = new bool[cols, rows];
        var q = new Queue<(int, int)>();
        int si = (int)Math.Round((start.X - min.X) / step), sj = (int)Math.Round((start.Y - min.Y) / step);
        Assert.True(fits[si, sj]);
        q.Enqueue((si, sj));
        seen[si, sj] = true;
        while (q.Count > 0)
        {
            (int i, int j) = q.Dequeue();
            for (int di = -1; di <= 1; di++)
            for (int dj = -1; dj <= 1; dj++)
            {
                int ni = i + di, nj = j + dj;
                if (ni < 0 || nj < 0 || ni >= cols || nj >= rows || seen[ni, nj] || !fits[ni, nj]) continue;
                seen[ni, nj] = true;
                q.Enqueue((ni, nj));
            }
        }

        var sealedPockets = new List<Vector2>();
        var slivers = new List<Vector2>();
        for (int i = 0; i < cols; i++)
        for (int j = 0; j < rows; j++)
        {
            if (!fits[i, j]) continue;
            if (!seen[i, j]) { sealedPockets.Add(At(i, j)); continue; }
            if (m.FreeDirections(At(i, j), Rx - 1f, Ry - 0.5f, 12f) < 3) slivers.Add(At(i, j));
        }
        Assert.True(sealedPockets.Count == 0, $"{sealedPockets.Count} sealed pocket positions, first at {sealedPockets.FirstOrDefault()}");
        Assert.True(slivers.Count == 0, $"{slivers.Count} dead-end sliver positions, first at {slivers.FirstOrDefault()}");

        foreach (MapSpawn e in m.EnemySpawns)
        {
            Vector2 w = MapData.CellToWorld(e.X, e.Y);
            Assert.True(seen[(int)Math.Round((w.X - min.X) / step), (int)Math.Round((w.Y - min.Y) / step)], $"spawn {e.X},{e.Y} not reachable by the feet ellipse");
        }
    }

    [Fact]
    public void FindGapEscape_MovesAWedgedCharacterOut_AndLeavesOthersAlone()
    {
        var m = MapData.Parse(
            ".....\n" +
            ".fc..\n" +
            ".....\n");
        // Open ground and pressing against a wall: no action.
        Assert.Null(m.FindGapEscape(MapData.CellToWorld(3, 0)));
        // Overlapping the crate: moved to the open (clear of everything, with margin).
        Vector2 inside = MapData.CellToWorld(2, 1) + new Vector2(2, 0);
        Vector2? to = m.FindGapEscape(inside);
        Assert.NotNull(to);
        Assert.True(m.EllipseFits(to!.Value, Rx + 6f, Ry + 3f));
        Assert.True(Vector2.Distance(inside, to.Value) < 80f);
    }

    [Fact]
    public void CabinAndWoodpile_TouchEdgeToEdge()
    {
        var m = MapData.Parse("....\n.LLv\n.LL.\n");
        Vector2[] pile = MapData.PropFootprint(3, 1);
        // They share a whole edge: the pile's top and left vertices are the cabin cell's right and bottom vertices.
        Vector2[] cell = MapData.CellDiamond(2, 1);
        Assert.Equal(cell[1], pile[0]);
        Assert.Equal(cell[2], pile[3]);
        Vector2 mid = (cell[1] + cell[2]) * 0.5f;
        Assert.True(m.PointBlocked(mid + new Vector2(-2, -1)));
        Assert.True(m.PointBlocked(mid + new Vector2(2, 1)));
    }
}
