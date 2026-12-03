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
    /// <summary>Half-extents of a prop's walkable-blocking footprint diamond (matches Pillar.tscn).</summary>
    public const float PropHalfWidth = 16f;
    public const float PropHalfHeight = 8f;

    private readonly CellKind[] _cells;
    private readonly char[] _glyphs;
    private readonly List<MapProp> _props = new();
    private readonly List<MapObject> _objects = new();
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
            else if (MapLegend.IsProp(c))
            {
                map._cells[i] = CellKind.Floor;
                map._props.Add(new MapProp(c, x, y));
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

    /// <summary>The map character at a cell (' ' for void and outside the grid).</summary>
    public char GlyphAt(int x, int y) => InBounds(x, y) ? _glyphs[y * Width + x] : ' ';

    /// <summary>
    /// The floor character to draw under a cell: the cell's own for floor cells; for anything else that isn't void
    /// (walls, props, spawns, objects) the most common floor character among its four neighbours, ties going to the
    /// first in N, E, S, W order (grid y-1, x+1, y+1, x-1), else <see cref="MapLegend.DefaultFloor"/>. Void: '\0'.
    /// </summary>
    public char FloorGlyphAt(int x, int y)
    {
        char own = GlyphAt(x, y);
        if (MapLegend.IsVoid(own)) return '\0';
        if (MapLegend.IsFloor(own)) return own;
        Span<char> n = stackalloc char[4] { GlyphAt(x, y - 1), GlyphAt(x + 1, y), GlyphAt(x, y + 1), GlyphAt(x - 1, y) };
        char best = MapLegend.DefaultFloor;
        int bestCount = 0;
        for (int i = 0; i < 4; i++)
        {
            if (!MapLegend.IsFloor(n[i])) continue;
            int count = 0;
            for (int j = 0; j < 4; j++) if (n[j] == n[i]) count++;
            if (count > bestCount) { best = n[i]; bestCount = count; }
        }
        return best;
    }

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

    public bool HasProp(int x, int y)
    {
        foreach (MapProp p in _props)
            if (p.X == x && p.Y == y) return true;
        return false;
    }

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

    /// <summary>True if a world point is inside a wall/object/void cell or a prop footprint.</summary>
    public bool PointBlocked(Vector2 p)
    {
        (int cx, int cy) = WorldToCell(p);
        if (GetCell(cx, cy) != CellKind.Floor) return true;
        foreach (MapProp prop in _props)
        {
            Vector2 d = p - CellToWorld(prop.X, prop.Y);
            if (MathF.Abs(d.X) / PropHalfWidth + MathF.Abs(d.Y) / PropHalfHeight < 1f) return true;
        }
        return false;
    }
}
