using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core;

/// <summary>What a map cell contains. Props and the player start sit on top of a <see cref="Floor"/> cell.</summary>
public enum CellKind : byte
{
    /// <summary>No tile (outside the playable area).</summary>
    Void = 0,
    Floor = 1,
    Wall = 2,
    /// <summary>Covered by a large object (a building, a well): blocks walking and sight like a wall, but has no wall tile.</summary>
    Object = 3,
    /// <summary>Water ('~'): blocks walking, navigation and sight like a wall, but has a floor tile (water) and no wall tile.</summary>
    Water = 4,
}

/// <summary>A prop placed on a floor cell (e.g. a pillar). <see cref="Kind"/> is the legend character.</summary>
public readonly record struct MapProp(char Kind, int X, int Y);

/// <summary>
/// A large object (upper-case letter in the map) covering the cells <see cref="X"/>..X+Width-1 (grid +x, "col") and
/// <see cref="Y"/>..Y+Height-1 (grid +y, "row").
/// </summary>
public readonly record struct MapObject(char Kind, int X, int Y, int Width, int Height);

/// <summary>An enemy spawn point on a floor cell. <see cref="Kind"/> is the legend character (e.g. 'e').</summary>
public readonly record struct MapSpawn(char Kind, int X, int Y);

/// <summary>
/// Engine-free tile map description, parsed from a plain-text file (one character per cell, one line per row).
/// Legend: see <see cref="MapLegend"/> ('.' floor, '#' wall, lower-case letters props, upper-case letters large
/// objects, 'P' player start, 'e' enemy spawn, ' ' or '_' void).
/// Grid cell (x, y) maps to screen via <see cref="IsoMath.GridToScreen"/>: +x goes down-right, +y goes down-left.
/// This matches a Godot TileMapLayer with tile_shape=isometric, layout=diamond-down, 64x32 tiles.
/// </summary>
public sealed class MapData
{
    /// <summary>
    /// Half-extents of a prop's blocking footprint diamond: the whole cell (same as a wall cell). A smaller footprint
    /// left slivers and wedges between neighbouring props and walls that were narrower than a character but still
    /// enterable, which trapped the player; with whole cells, blockers touch edge to edge and every gap is a whole cell.
    /// </summary>
    public const float PropHalfWidth = IsoMath.TileWidth * 0.5f;
    public const float PropHalfHeight = IsoMath.TileHeight * 0.5f;

    private readonly CellKind[] _cells;
    private readonly char[] _glyphs;
    private readonly bool[] _propAt;
    private readonly List<MapProp> _props = new();
    private readonly List<MapObject> _objects = new();
    private readonly SortedDictionary<char, List<(int X, int Y)>> _exits = new();
    private readonly List<MapSpawn> _enemySpawns = new();

    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<MapProp> Props => _props;

    /// <summary>Large objects (buildings, wells...), one rectangle per object, in reading order of their first cell.</summary>
    public IReadOnlyList<MapObject> Objects => _objects;

    /// <summary>Enemy spawn cells ('e'), in reading order. Spawn cells are walkable floor.</summary>
    public IReadOnlyList<MapSpawn> EnemySpawns => _enemySpawns;

    /// <summary>Player start cell, or null if the map has no 'P'.</summary>
    public (int X, int Y)? PlayerStart { get; private set; }

    private MapData(int width, int height)
    {
        Width = width;
        Height = height;
        _cells = new CellKind[width * height];
        _glyphs = new char[width * height];
        _propAt = new bool[width * height];
        Array.Fill(_glyphs, ' ');
    }

    /// <summary>Parses map text. Rows may be ragged; short rows are padded with void. Throws on empty input or unknown characters.</summary>
    public static MapData Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = new List<string>();
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            rows.Add(raw.TrimEnd('\r'));
        while (rows.Count > 0 && rows[^1].Length == 0) rows.RemoveAt(rows.Count - 1);
        if (rows.Count == 0) throw new ArgumentException("Map text is empty.", nameof(text));

        int width = 0;
        foreach (string r in rows) width = Math.Max(width, r.Length);
        if (width == 0) throw new ArgumentException("Map text has no columns.", nameof(text));

        var map = new MapData(width, rows.Count);
        for (int y = 0; y < rows.Count; y++)
        for (int x = 0; x < rows[y].Length; x++)
        {
            char c = rows[y][x];
            int i = y * width + x;
            if (MapLegend.IsVoid(c)) continue;
            map._glyphs[i] = c;
            if (MapLegend.IsFloor(c))
                map._cells[i] = CellKind.Floor;
            else if (MapLegend.IsWater(c))
                map._cells[i] = CellKind.Water;
            else if (MapLegend.IsWall(c))
                map._cells[i] = CellKind.Wall;
            else if (c == MapLegend.PlayerStart)
            {
                map._cells[i] = CellKind.Floor;
                map.PlayerStart = (x, y);
            }
            else if (c == MapLegend.EnemySpawn)
            {
                map._cells[i] = CellKind.Floor;
                map._enemySpawns.Add(new MapSpawn(c, x, y));
            }
            else if (MapLegend.IsExit(c))
            {
                map._cells[i] = CellKind.Floor;
                if (!map._exits.TryGetValue(c, out var list)) map._exits[c] = list = new List<(int X, int Y)>();
                list.Add((x, y));
            }
            else if (MapLegend.IsProp(c))
            {
                map._cells[i] = CellKind.Floor;
                map._props.Add(new MapProp(c, x, y));
                map._propAt[i] = true;
            }
            else if (MapLegend.IsObject(c))
                map._cells[i] = CellKind.Object;
            else
                throw new FormatException($"Unknown map character '{c}' at ({x},{y}).");
        }
        map.GroupObjects();
        return map;
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    /// <summary>Cell contents; anything outside the grid is <see cref="CellKind.Void"/>.</summary>
    public CellKind GetCell(int x, int y) => InBounds(x, y) ? _cells[y * Width + x] : CellKind.Void;

    public bool IsWall(int x, int y) => GetCell(x, y) == CellKind.Wall;

    /// <summary>Exit marker digits used in this map, ascending.</summary>
    public IReadOnlyCollection<char> ExitMarkers => _exits.Keys;

    /// <summary>Cells of an exit marker, in reading order (empty if the map doesn't have it).</summary>
    public IReadOnlyList<(int X, int Y)> ExitCells(char marker)
        => _exits.TryGetValue(marker, out var list) ? list : Array.Empty<(int X, int Y)>();

    /// <summary>The exit marker at a cell, or null.</summary>
    public char? ExitAt(int x, int y) => MapLegend.IsExit(GlyphAt(x, y)) ? GlyphAt(x, y) : null;

    /// <summary>The exit marker under a world position (e.g. the player's feet), or null.</summary>
    public char? ExitAt(Vector2 world)
    {
        (int x, int y) = WorldToCell(world);
        return ExitAt(x, y);
    }

    /// <summary>The map character at a cell (' ' for void and outside the grid).</summary>
    public char GlyphAt(int x, int y) => InBounds(x, y) ? _glyphs[y * Width + x] : ' ';

    /// <summary>
    /// The ground letter whose floor tile goes under a cell (see <see cref="MapLegend.GroundOf"/>): the cell's own for
    /// floors and water, water ('~') for a dock deck. For anything else that isn't void (walls, props, spawns, markers,
    /// objects) it is taken from the four neighbours' ground (a deck counts as water), most common first, ties going to
    /// the first in N, E, S, W order (grid y-1, x+1, y+1, x-1): for an object (a boat, a building) any ground counts; for
    /// everything else land beats water, so a tree or a marker on the shore stands on the land, and only cells with
    /// nothing but water/decks around them (a marker or a prop on a pier) get water. With no ground neighbour at all (not a
    /// wall), the nearest ground reached through the neighbouring props/objects; else <see cref="MapLegend.DefaultFloor"/>.
    /// Void: '\0'.
    /// </summary>
    public char FloorGlyphAt(int x, int y)
    {
        char own = GlyphAt(x, y);
        if (MapLegend.IsVoid(own)) return '\0';
        char ground = MapLegend.GroundOf(own);
        if (ground != '\0') return ground;
        Span<char> n = stackalloc char[4]
        {
            MapLegend.GroundOf(GlyphAt(x, y - 1)), MapLegend.GroundOf(GlyphAt(x + 1, y)),
            MapLegend.GroundOf(GlyphAt(x, y + 1)), MapLegend.GroundOf(GlyphAt(x - 1, y)),
        };
        char best = '\0';
        if (GetCell(x, y) != CellKind.Object) best = MostCommon(n, landOnly: true);
        if (best == '\0') best = MostCommon(n, landOnly: false);
        if (best == '\0' && !IsWall(x, y)) best = NearestFloorThroughObjects(x, y) ?? '\0';
        return best == '\0' ? MapLegend.DefaultFloor : best;

        static char MostCommon(ReadOnlySpan<char> n, bool landOnly)
        {
            char best = '\0';
            int bestCount = 0;
            for (int i = 0; i < n.Length; i++)
            {
                if (n[i] == '\0' || (landOnly && n[i] == MapLegend.Water)) continue;
                int count = 0;
                for (int j = 0; j < n.Length; j++) if (n[j] == n[i]) count++;
                if (count > bestCount) { best = n[i]; bestCount = count; }
            }
            return best;
        }
    }

    /// <summary>
    /// For a prop/object cell with no ground next to it (the middle of a bed, a table ringed by walls): the ground
    /// letter found by spreading outwards over neighbouring non-wall, non-ground cells, nearest first, in N, E, S, W order.
    /// Null if the cluster touches no ground.
    /// </summary>
    private char? NearestFloorThroughObjects(int x0, int y0)
    {
        var seen = new HashSet<int> { y0 * Width + x0 };
        var queue = new Queue<(int X, int Y)>();
        queue.Enqueue((x0, y0));
        ReadOnlySpan<(int, int)> dirs = stackalloc (int, int)[] { (0, -1), (1, 0), (0, 1), (-1, 0) };
        while (queue.Count > 0)
        {
            (int cx, int cy) = queue.Dequeue();
            foreach ((int dx, int dy) in dirs)
            {
                int nx = cx + dx, ny = cy + dy;
                char g = GlyphAt(nx, ny);
                if (!InBounds(nx, ny) || MapLegend.IsVoid(g) || MapLegend.IsWall(g) || !seen.Add(ny * Width + nx)) continue;
                char ground = MapLegend.GroundOf(g);
                if (ground != '\0') return ground;
                queue.Enqueue((nx, ny));
            }
        }
        return null;
    }

    /// <summary>
    /// True for a dock deck: a walkable cell (or a prop's cell) whose ground is water, i.e. a '+' or a marker, spawn or
    /// prop out on a pier. The level draws a deck piece there (see Game.Core.World.DockDecks).
    /// </summary>
    public bool IsDeck(int x, int y) => GetCell(x, y) == CellKind.Floor && FloorGlyphAt(x, y) == MapLegend.Water;

    /// <summary>True for a water cell ('~').</summary>
    public bool IsWater(int x, int y) => GetCell(x, y) == CellKind.Water;

    /// <summary>
    /// Which neighbours of a wall cell are walls too, as a bit mask in the Gridwright convention:
    /// 1 = grid y-1 (screen up-right), 2 = x+1 (down-right), 4 = y+1 (down-left), 8 = x-1 (up-left). 0 for non-walls.
    /// </summary>
    public int JoinMask(int x, int y)
    {
        if (!IsWall(x, y)) return 0;
        int m = 0;
        if (IsWall(x, y - 1)) m |= 1;
        if (IsWall(x + 1, y)) m |= 2;
        if (IsWall(x, y + 1)) m |= 4;
        if (IsWall(x - 1, y)) m |= 8;
        return m;
    }

    /// <summary>Groups object cells into rectangles: grow right along the row, then down while the whole run matches.</summary>
    private void GroupObjects()
    {
        var used = new bool[Width * Height];
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int i = y * Width + x;
            if (used[i] || _cells[i] != CellKind.Object) continue;
            char k = _glyphs[i];
            int w = 1;
            while (x + w < Width && !used[i + w] && _glyphs[i + w] == k) w++;
            int h = 1;
            while (y + h < Height && RunMatches(x, y + h, w, k, used)) h++;
            for (int yy = y; yy < y + h; yy++)
            for (int xx = x; xx < x + w; xx++)
                used[yy * Width + xx] = true;
            _objects.Add(new MapObject(k, x, y, w, h));
        }
    }

    private bool RunMatches(int x, int y, int w, char k, bool[] used)
    {
        for (int xx = x; xx < x + w; xx++)
        {
            int i = y * Width + xx;
            if (used[i] || _glyphs[i] != k) return false;
        }
        return true;
    }

    /// <summary>
    /// World position of the middle of an object's footprint (for a 1x1 object the cell centre; for 2x2 the corner the
    /// four cells share). Large objects are placed and Y-sorted at this point.
    /// </summary>
    public static Vector2 ObjectCenter(MapObject o)
        => IsoMath.GridToScreen(new Vector2(o.X + (o.Width - 1) * 0.5f, o.Y + (o.Height - 1) * 0.5f));

    /// <summary>The four corners (top, right, bottom, left) of an object's whole footprint, in world space.</summary>
    public static Vector2[] ObjectFootprint(MapObject o)
    {
        float x0 = o.X - 0.5f, y0 = o.Y - 0.5f, x1 = o.X + o.Width - 0.5f, y1 = o.Y + o.Height - 0.5f;
        return new[]
        {
            IsoMath.GridToScreen(new Vector2(x0, y0)), IsoMath.GridToScreen(new Vector2(x1, y0)),
            IsoMath.GridToScreen(new Vector2(x1, y1)), IsoMath.GridToScreen(new Vector2(x0, y1)),
        };
    }

    /// <summary>True for floor cells that don't hold a prop.</summary>
    public bool IsWalkable(int x, int y) => GetCell(x, y) == CellKind.Floor && !HasProp(x, y);

    public bool HasProp(int x, int y) => InBounds(x, y) && _propAt[y * Width + x];

    /// <summary>Screen/world position of a cell's centre.</summary>
    public static Vector2 CellToWorld(int x, int y) => IsoMath.GridToScreen(new Vector2(x, y));

    /// <summary>The cell containing a world position (cells are diamonds centred on <see cref="CellToWorld"/>).</summary>
    public static (int X, int Y) WorldToCell(Vector2 world)
    {
        Vector2 g = IsoMath.ScreenToGrid(world);
        return ((int)MathF.Round(g.X), (int)MathF.Round(g.Y));
    }

    /// <summary>
    /// Deterministic floor variant in [0, <paramref name="variantCount"/>) for a cell, so the floor looks varied
    /// but identically on every run (and in tests). Not a gameplay RNG.
    /// </summary>
    public static int FloorVariant(int x, int y, int variantCount)
    {
        if (variantCount <= 1) return 0;
        unchecked
        {
            uint h = (uint)x * 73856093u ^ (uint)y * 19349663u;
            h ^= h >> 13;
            h *= 0x85EBCA6Bu;
            h ^= h >> 16;
            return (int)(h % (uint)variantCount);
        }
    }

    /// <summary>Four corners (top, right, bottom, left) of a cell's diamond, in world space.</summary>
    public static Vector2[] CellDiamond(int x, int y)
    {
        Vector2 c = CellToWorld(x, y);
        float hw = IsoMath.TileWidth * 0.5f, hh = IsoMath.TileHeight * 0.5f;
        return new[]
        {
            c + new Vector2(0, -hh), c + new Vector2(hw, 0), c + new Vector2(0, hh), c + new Vector2(-hw, 0),
        };
    }

    /// <summary>Four corners of a prop's footprint diamond centred on its cell, in world space.</summary>
    public static Vector2[] PropFootprint(int x, int y)
    {
        Vector2 c = CellToWorld(x, y);
        return new[]
        {
            c + new Vector2(0, -PropHalfHeight), c + new Vector2(PropHalfWidth, 0),
            c + new Vector2(0, PropHalfHeight), c + new Vector2(-PropHalfWidth, 0),
        };
    }

    /// <summary>The whole grid as one outline (a rotated rectangle) in world space, clockwise on screen.</summary>
    public Vector2[] GridOutline()
    {
        // Cell (x, y) is a diamond centred on grid (x, y) and spanning +-0.5 in grid space.
        return new[]
        {
            IsoMath.GridToScreen(new Vector2(-0.5f, -0.5f)),
            IsoMath.GridToScreen(new Vector2(Width - 0.5f, -0.5f)),
            IsoMath.GridToScreen(new Vector2(Width - 0.5f, Height - 0.5f)),
            IsoMath.GridToScreen(new Vector2(-0.5f, Height - 0.5f)),
        };
    }

    /// <summary>
    /// World-space segments along every side of a floor cell that faces void (or the outside of the grid): the true
    /// edges of the walkable world. Sides between two non-void cells (e.g. where two areas are joined) get none.
    /// </summary>
    public List<(Vector2 A, Vector2 B)> VoidEdges()
    {
        var edges = new List<(Vector2, Vector2)>();
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            if (GetCell(x, y) != CellKind.Floor) continue;
            if (GetCell(x + 1, y) == CellKind.Void) edges.Add((Corner(x + 0.5f, y - 0.5f), Corner(x + 0.5f, y + 0.5f)));
            if (GetCell(x - 1, y) == CellKind.Void) edges.Add((Corner(x - 0.5f, y - 0.5f), Corner(x - 0.5f, y + 0.5f)));
            if (GetCell(x, y + 1) == CellKind.Void) edges.Add((Corner(x - 0.5f, y + 0.5f), Corner(x + 0.5f, y + 0.5f)));
            if (GetCell(x, y - 1) == CellKind.Void) edges.Add((Corner(x - 0.5f, y - 0.5f), Corner(x + 0.5f, y - 0.5f)));
        }
        return edges;

        static Vector2 Corner(float gx, float gy) => IsoMath.GridToScreen(new Vector2(gx, gy));
    }

    /// <summary>Axis-aligned world-space bounding box of the grid (min, max).</summary>
    public (Vector2 Min, Vector2 Max) WorldBounds()
    {
        Vector2[] o = GridOutline();
        Vector2 min = o[0], max = o[0];
        foreach (Vector2 p in o)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }
        return (min, max);
    }

    /// <summary>
    /// Whether the straight segment a-b passes through anything that blocks walking: a wall or void cell, or a
    /// prop footprint. Sampled every <paramref name="step"/> pixels (default 4, finer than any obstacle).
    /// Used to prove navigation paths avoid obstacles. Not a physics query.
    /// </summary>
    public bool SegmentBlocked(Vector2 a, Vector2 b, float step = 4f)
    {
        float len = Vector2.Distance(a, b);
        int n = Math.Max(1, (int)MathF.Ceiling(len / step));
        for (int i = 0; i <= n; i++)
        {
            Vector2 p = Vector2.Lerp(a, b, i / (float)n);
            if (PointBlocked(p)) return true;
        }
        return false;
    }

    /// <summary>True if a world point is inside a wall/object/water/void cell or a prop footprint.</summary>
    public bool PointBlocked(Vector2 p)
    {
        (int cx, int cy) = WorldToCell(p);
        if (GetCell(cx, cy) != CellKind.Floor) return true;
        // A prop footprint is at most its cell's diamond, so only the props around this cell can contain the point
        // (looked up by cell: this runs for every line-of-sight and feet sample, and joined maps have many props).
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (!HasProp(cx + dx, cy + dy)) continue;
            Vector2 d = p - CellToWorld(cx + dx, cy + dy);
            if (MathF.Abs(d.X) / PropHalfWidth + MathF.Abs(d.Y) / PropHalfHeight < 1f) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether an ellipse (half-extents <paramref name="rx"/>, <paramref name="ry"/> in world pixels, e.g. a character's
    /// feet) centred at <paramref name="center"/> overlaps nothing that blocks walking. Sampled on its outline and
    /// centre; the blockers are whole-cell diamonds, so this is exact enough for a few px of clearance.
    /// </summary>
    public bool EllipseFits(Vector2 center, float rx, float ry, int samples = 16)
    {
        if (PointBlocked(center)) return false;
        for (int i = 0; i < samples; i++)
        {
            float a = i * (MathF.PI * 2f / samples);
            if (PointBlocked(center + new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry))) return false;
        }
        return true;
    }

    /// <summary>
    /// How many of the 8 screen directions an ellipse at <paramref name="center"/> can move <paramref name="distance"/>
    /// pixels in without hitting anything (0..8). A character in a dead-end sliver has few; in the open, 8.
    /// </summary>
    public int FreeDirections(Vector2 center, float rx, float ry, float distance)
    {
        int free = 0;
        for (int d = 0; d < 8; d++)
        {
            Vector2 dir = IsoMath.DirectionVector(d);
            Vector2 step = new(dir.X, dir.Y * IsoMath.DefaultYScale);
            bool ok = true;
            for (float t = 2f; t <= distance && ok; t += 2f)
                ok = EllipseFits(center + step * t, rx, ry, 8);
            if (ok) free++;
        }
        return free;
    }

    /// <summary>
    /// The closest point to <paramref name="from"/> (searched on rings up to <paramref name="maxRadius"/> px) where an
    /// ellipse fits with at least <paramref name="clearance"/> px to spare, or null. Used to get a character out of a gap
    /// it is wedged in.
    /// </summary>
    public Vector2? NearestRoomyPoint(Vector2 from, float rx, float ry, float clearance, float maxRadius = 160f)
    {
        for (float r = 0f; r <= maxRadius; r += 4f)
        {
            int n = r == 0f ? 1 : Math.Max(8, (int)(r * 0.8f));
            for (int i = 0; i < n; i++)
            {
                float a = i * (MathF.PI * 2f / n);
                Vector2 p = from + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r * IsoMath.DefaultYScale);
                if (EllipseFits(p, rx + clearance, ry + clearance * IsoMath.DefaultYScale)) return p;
            }
        }
        return null;
    }

    /// <summary>Feet ellipse of the player and enemies (matches the ConvexPolygonShape2D in Player.tscn / Enemy.tscn).</summary>
    public const float FeetHalfWidth = 9f;
    public const float FeetHalfHeight = 4.5f;

    /// <summary>
    /// Safety net for a character that wants to move but isn't getting anywhere: if it overlaps something or sits in a
    /// dead-end sliver (at most 2 of 8 directions open for 12 px), returns the nearest open spot (within 160 px) to move
    /// it to; null when it is in the open or merely pressing against a wall (the caller should do nothing).
    /// </summary>
    public Vector2? FindGapEscape(Vector2 position)
    {
        bool overlapping = !EllipseFits(position, FeetHalfWidth, FeetHalfHeight);
        if (!overlapping && FreeDirections(position, FeetHalfWidth - 1f, FeetHalfHeight - 0.5f, 12f) > 2) return null;
        return NearestRoomyPoint(position, FeetHalfWidth, FeetHalfHeight, 6f);
    }
}
