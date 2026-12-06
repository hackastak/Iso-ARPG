using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Game.Core.World;

/// <summary>
/// Where every area sits on the world grid, and the combined map of the areas that are loaded together.
/// <para>
/// Areas joined by <see cref="AreaExitDef.Seamless"/> links form a <b>component</b>: one iso grid on which each area has
/// a fixed cell offset, chosen so the two exits' marker cells of each link land on the same cells (the maps overlap by
/// those cells, usually a shared border row or column). Offsets are normalised so the component's top-left is (0,0);
/// they never change while the game runs, so world positions are stable as neighbours load and unload.
/// </para>
/// <para>
/// Where two areas of a component overlap, their cells must agree and be plain floor or wall (no props, spawns or
/// buildings), so the combined map is well defined and nothing is spawned twice. Seamless markers and 'P' become the
/// floor around them in the combined map; swap-exit markers stay, so walking onto one still travels.
/// </para>
/// Positions in saves stay <b>area-local</b> (pixels relative to the area's own cell (0,0)); convert with
/// <see cref="ToWorld"/> / <see cref="ToLocal"/>.
/// </summary>
public sealed class WorldLayout
{
    private readonly Dictionary<string, (int X, int Y)> _offset = new();
    private readonly Dictionary<string, int> _component = new();
    private readonly Dictionary<int, (int W, int H)> _sizes = new();
    private readonly Dictionary<string, MapData> _maps;
    private readonly Dictionary<string, List<string>> _neighbours = new();
    private readonly List<string> _order = new();

    public WorldDef World { get; }

    private WorldLayout(WorldDef world, Dictionary<string, MapData> maps)
    {
        World = world;
        _maps = maps;
    }

    /// <summary>
    /// Lays out every area that has a map. Problems (misaligned or disagreeing overlaps, seamless loops that don't
    /// close) go to <paramref name="errors"/>; the layout is still usable, with the offending link treated as absent.
    /// </summary>
    public static WorldLayout Build(WorldDef world, IReadOnlyDictionary<string, MapData> maps, out List<string> errors)
    {
        errors = new List<string>();
        var layout = new WorldLayout(world, new Dictionary<string, MapData>(maps));
        var areas = world.Areas.Where(a => maps.ContainsKey(a.Id)).ToList();
        foreach (AreaDef a in areas) layout._order.Add(a.Id);
        foreach (AreaDef a in areas) layout._neighbours[a.Id] = new List<string>();

        int component = 0;
        foreach (AreaDef root in areas)
        {
            if (layout._component.ContainsKey(root.Id)) continue;
            var placed = new Dictionary<string, (int X, int Y)> { [root.Id] = (0, 0) };
            var queue = new Queue<string>();
            queue.Enqueue(root.Id);
            while (queue.Count > 0)
            {
                string id = queue.Dequeue();
                AreaDef a = world.Find(id)!;
                foreach (AreaExitDef e in a.Exits)
                {
                    if (!e.Seamless || !maps.ContainsKey(e.TargetArea ?? "")) continue;
                    AreaDef? b = world.Find(e.TargetArea);
                    AreaExitDef? back = b?.ExitByName(e.TargetExit ?? "");
                    if (b == null || back == null || !back.Seamless) continue; // WorldDef.Validate reports these
                    IReadOnlyList<(int X, int Y)> ca = maps[a.Id].ExitCells(e.Marker), cb = maps[b.Id].ExitCells(back.Marker);
                    if (ca.Count == 0 || cb.Count == 0) continue;
                    (int X, int Y) oa = placed[a.Id];
                    (int X, int Y) ob = (oa.X + ca[0].X - cb[0].X, oa.Y + ca[0].Y - cb[0].Y);
                    var sa = new HashSet<(int, int)>(ca.Select(c => (c.X + oa.X, c.Y + oa.Y)));
                    var sb = new HashSet<(int, int)>(cb.Select(c => (c.X + ob.X, c.Y + ob.Y)));
                    if (!sa.SetEquals(sb))
                    {
                        errors.Add($"{a.Id}/{e.Name} <-> {b.Id}/{back.Name}: the marker cells don't line up (different shape); link ignored.");
                        continue;
                    }
                    if (placed.TryGetValue(b.Id, out (int X, int Y) existing))
                    {
                        if (existing != ob) errors.Add($"{a.Id}/{e.Name} <-> {b.Id}/{back.Name}: a loop of seamless links doesn't close; link ignored.");
                        else AddNeighbour(layout, a.Id, b.Id);
                        continue;
                    }
                    placed[b.Id] = ob;
                    AddNeighbour(layout, a.Id, b.Id);
                    queue.Enqueue(b.Id);
                }
            }
            int minX = placed.Values.Min(o => o.X), minY = placed.Values.Min(o => o.Y);
            int w = 0, h = 0;
            foreach ((string id, (int X, int Y) o) in placed)
            {
                (int X, int Y) n = (o.X - minX, o.Y - minY);
                layout._offset[id] = n;
                layout._component[id] = component;
                w = Math.Max(w, n.X + maps[id].Width);
                h = Math.Max(h, n.Y + maps[id].Height);
            }
            layout._sizes[component] = (w, h);
            component++;
        }

        // Overlaps inside a component must agree and hold only floor or wall.
        for (int i = 0; i < layout._order.Count; i++)
        for (int j = i + 1; j < layout._order.Count; j++)
        {
            string a = layout._order[i], b = layout._order[j];
            if (layout._component[a] != layout._component[b]) continue;
            foreach (string problem in layout.OverlapProblems(a, b)) errors.Add(problem);
        }
        return layout;
    }

    private static void AddNeighbour(WorldLayout l, string a, string b)
    {
        if (!l._neighbours[a].Contains(b)) l._neighbours[a].Add(b);
        if (!l._neighbours[b].Contains(a)) l._neighbours[b].Add(a);
    }

    private IEnumerable<string> OverlapProblems(string a, string b)
    {
        (int X, int Y) oa = _offset[a], ob = _offset[b];
        MapData ma = _maps[a], mb = _maps[b];
        int x0 = Math.Max(oa.X, ob.X), y0 = Math.Max(oa.Y, ob.Y);
        int x1 = Math.Min(oa.X + ma.Width, ob.X + mb.Width), y1 = Math.Min(oa.Y + ma.Height, ob.Y + mb.Height);
        int reported = 0;
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            char ga = CombinedGlyph(a, x - oa.X, y - oa.Y), gb = CombinedGlyph(b, x - ob.X, y - ob.Y);
            if (MapLegend.IsVoid(ga) || MapLegend.IsVoid(gb)) continue;
            string? why = ga != gb ? $"'{ga}' vs '{gb}'"
                : !(MapLegend.IsFloor(ga) || MapLegend.IsWall(ga)) ? $"'{ga}' (only floor or wall may overlap)" : null;
            if (why == null) continue;
            if (reported++ < 5)
                yield return $"{a} ({x - oa.X},{y - oa.Y}) and {b} ({x - ob.X},{y - ob.Y}) overlap but differ: {why}.";
        }
    }

    /// <summary>
    /// An area cell as it appears in the combined map: seamless exit markers and the player start become the floor
    /// around them; everything else is the map's own letter.
    /// </summary>
    public char CombinedGlyph(string areaId, int x, int y)
    {
        MapData m = _maps[areaId];
        char g = m.GlyphAt(x, y);
        if (g == MapLegend.PlayerStart) return WalkableFloor(m, x, y);
        if (MapLegend.IsExit(g) && World.Find(areaId)?.ExitByMarker(g) is { Seamless: true }) return WalkableFloor(m, x, y);
        return g;

        // The floor letter the cell becomes: its ground, but a deck where that is water (it stays walkable).
        static char WalkableFloor(MapData m, int x, int y)
            => m.FloorGlyphAt(x, y) is var f && f == MapLegend.Water ? MapLegend.Deck : f;
    }

    public bool Contains(string? areaId) => areaId != null && _offset.ContainsKey(areaId);
    public MapData MapOf(string areaId) => _maps[areaId];
    public (int X, int Y) Offset(string areaId) => _offset[areaId];
    public int ComponentOf(string areaId) => _component[areaId];
    public (int Width, int Height) ComponentSize(string areaId) => _sizes[_component[areaId]];

    /// <summary>Areas joined to <paramref name="areaId"/> by a seamless link, in world order.</summary>
    public IReadOnlyList<string> SeamlessNeighbours(string areaId)
        => _order.Where(id => _neighbours.TryGetValue(areaId, out var n) && n.Contains(id)).ToList();

    /// <summary>What should be loaded while the player is in <paramref name="current"/>: it plus its seamless neighbours.</summary>
    public IReadOnlyList<string> LoadSet(string current)
    {
        var r = new List<string> { current };
        r.AddRange(SeamlessNeighbours(current));
        return r;
    }

    /// <summary>World pixel position of an area's cell (0,0) centre.</summary>
    public Vector2 Origin(string areaId) => MapData.CellToWorld(_offset[areaId].X, _offset[areaId].Y);
    public Vector2 ToWorld(string areaId, Vector2 local) => local + Origin(areaId);
    public Vector2 ToLocal(string areaId, Vector2 world) => world - Origin(areaId);
    public (int X, int Y) ToWorldCell(string areaId, int x, int y) => (x + _offset[areaId].X, y + _offset[areaId].Y);

    /// <summary>True if the area has a non-void cell at world cell (<paramref name="wx"/>, <paramref name="wy"/>).</summary>
    public bool Covers(string areaId, int wx, int wy)
    {
        (int X, int Y) o = _offset[areaId];
        return !MapLegend.IsVoid(_maps[areaId].GlyphAt(wx - o.X, wy - o.Y));
    }

    /// <summary>
    /// The loaded area at a world cell. On cells two areas share (the join), <paramref name="prefer"/> wins if it is one
    /// of them, so the current area only changes once the player is fully across; otherwise the first in world order.
    /// </summary>
    public string? AreaAt(int wx, int wy, IEnumerable<string> loaded, string? prefer = null)
    {
        string? first = null;
        foreach (string id in _order)
        {
            if (!loaded.Contains(id) || !Covers(id, wx, wy)) continue;
            if (id == prefer) return id;
            first ??= id;
        }
        return first;
    }

    public string? AreaAt(Vector2 world, IEnumerable<string> loaded, string? prefer = null)
    {
        (int x, int y) = MapData.WorldToCell(world);
        return AreaAt(x, y, loaded, prefer);
    }

    /// <summary>
    /// The combined map of <paramref name="loaded"/> areas (all in one component): the size of the whole component, so
    /// cell coordinates and world positions don't move as areas load and unload; areas not loaded are void.
    /// </summary>
    public MapData Compose(IEnumerable<string> loaded)
    {
        var ids = _order.Where(loaded.Contains).ToList();
        if (ids.Count == 0) throw new ArgumentException("Nothing to compose.", nameof(loaded));
        int comp = _component[ids[0]];
        if (ids.Any(id => _component[id] != comp)) throw new ArgumentException("Areas from different components can't be loaded together.", nameof(loaded));
        (int w, int h) = _sizes[comp];
        var grid = new char[h, w];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            grid[y, x] = ' ';
        foreach (string id in ids)
        {
            (int ox, int oy) = _offset[id];
            MapData m = _maps[id];
            for (int y = 0; y < m.Height; y++)
            for (int x = 0; x < m.Width; x++)
            {
                char g = CombinedGlyph(id, x, y);
                if (MapLegend.IsVoid(g) || !MapLegend.IsVoid(grid[y + oy, x + ox])) continue; // first area wins (overlaps agree)
                grid[y + oy, x + ox] = g;
            }
        }
        var sb = new StringBuilder(w * h + h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++) sb.Append(grid[y, x]);
            sb.Append('\n');
        }
        // Keep the full size even if the last rows are void (Parse drops trailing empty rows, not rows of spaces).
        return MapData.Parse(sb.ToString());
    }

    /// <summary>World-space bounding box (min, max) of the given areas' grids.</summary>
    public (Vector2 Min, Vector2 Max) Bounds(IEnumerable<string> areas)
    {
        bool any = false;
        Vector2 min = default, max = default;
        foreach (string id in areas)
        {
            (Vector2 a, Vector2 b) = _maps[id].WorldBounds();
            Vector2 o = Origin(id);
            a += o;
            b += o;
            min = any ? Vector2.Min(min, a) : a;
            max = any ? Vector2.Max(max, b) : b;
            any = true;
        }
        return (min, max);
    }
}
