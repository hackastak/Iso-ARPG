using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core.World;

/// <summary>Where the player goes when entering an area, engine-free.</summary>
public static class AreaTransitions
{
    /// <summary>
    /// The cell to put the player on when arriving through the exit marked <paramref name="marker"/>: the middle marker
    /// cell's walkable neighbour (4-neighbourhood) that isn't an exit itself, preferring the one deepest inside the
    /// map (furthest from its edges). Null if the marker is missing or boxed in.
    /// </summary>
    public static (int X, int Y)? ArrivalCell(MapData map, char marker, ExitUse use = ExitUse.Walk)
    {
        IReadOnlyList<(int X, int Y)> cells = map.ExitCells(marker);
        if (cells.Count == 0) return null;
        if (use == ExitUse.Interact)
        {
            // A door: arrive on the marker itself, in front of the door (nothing fires until E is pressed).
            (int X, int Y) c = cells[(cells.Count - 1) / 2];
            return map.IsWalkable(c.X, c.Y) ? c : null;
        }
        // Try the middle cell first, then the others outwards from it.
        int mid = (cells.Count - 1) / 2;
        var order = new List<int>();
        for (int i = 0; i < cells.Count; i++) order.Add(i);
        order.Sort((a, b) => Math.Abs(a - mid) != Math.Abs(b - mid) ? Math.Abs(a - mid).CompareTo(Math.Abs(b - mid)) : a.CompareTo(b));
        foreach (int i in order)
        {
            (int x, int y) = cells[i];
            (int X, int Y)? best = null;
            int bestDepth = -1;
            foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy;
                if (!map.IsWalkable(nx, ny) || map.ExitAt(nx, ny) != null) continue;
                int depth = Math.Min(Math.Min(nx, ny), Math.Min(map.Width - 1 - nx, map.Height - 1 - ny));
                if (depth > bestDepth) { best = (nx, ny); bestDepth = depth; }
            }
            if (best != null) return best;
        }
        return null;
    }

    /// <summary>
    /// A safe place for the player in <paramref name="map"/>: <paramref name="wanted"/> if the feet fit there (e.g. a
    /// saved position), else the map's player start, else its first walkable cell, else the origin.
    /// </summary>
    public static Vector2 SafePosition(MapData map, Vector2? wanted)
    {
        if (wanted is { } w && map.EllipseFits(w, MapData.FeetHalfWidth, MapData.FeetHalfHeight)) return w;
        if (map.PlayerStart is { } s) return MapData.CellToWorld(s.X, s.Y);
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
            if (map.IsWalkable(x, y) && map.ExitAt(x, y) == null) return MapData.CellToWorld(x, y);
        return Vector2.Zero;
    }

    /// <summary>True if a cell of the marker is next to (4-neighbourhood) a large object, i.e. in front of a building.</summary>
    public static bool TouchesBuilding(MapData map, char marker)
    {
        foreach ((int x, int y) in map.ExitCells(marker))
            if (map.GetCell(x + 1, y) == CellKind.Object || map.GetCell(x - 1, y) == CellKind.Object ||
                map.GetCell(x, y + 1) == CellKind.Object || map.GetCell(x, y - 1) == CellKind.Object)
                return true;
        return false;
    }

    /// <summary>
    /// The swap travel that happens when the player uses (<paramref name="how"/>) marker <paramref name="marker"/> in
    /// area <paramref name="fromArea"/>: the exit, and the target area's cell to put the player on (inside a walk
    /// entrance, or on a door's marker in front of the door). Null if nothing happens: no such exit, a seamless one,
    /// one used the other way (walking over a door, E on a doorway), or bad target data.
    /// </summary>
    public static (AreaExitDef Exit, (int X, int Y) Arrival)? Resolve(WorldDef world, Func<string, MapData?> maps,
        string fromArea, char marker, ExitUse how)
    {
        AreaExitDef? exit = world.Find(fromArea)?.ExitByMarker(marker);
        if (exit == null || exit.Seamless || exit.Use != how) return null;
        AreaExitDef? entrance = world.Find(exit.TargetArea)?.ExitByName(exit.TargetExit);
        if (entrance == null || maps(exit.TargetArea) is not { } target) return null;
        return ArrivalCell(target, entrance.Marker, entrance.Use) is { } cell ? (exit, cell) : null;
    }

    /// <summary>Key of an enemy spawn for per-area state ("x,y" of its map cell).</summary>
    public static string SpawnKey(int x, int y) => $"{x},{y}";
}

/// <summary>
/// Fires when the player steps onto an exit marker, but only after they have stood off every marker since arriving,
/// so arriving next to (or on) an exit never bounces them straight back.
/// </summary>
public sealed class ExitTrigger
{
    private bool _armed;

    /// <summary>Call on arrival in an area: disarmed until the player is off all markers.</summary>
    public void Reset() => _armed = false;

    public bool Armed => _armed;

    /// <summary>Feed the marker under the player's feet each physics frame; returns the marker when the exit fires.</summary>
    public char? Update(char? markerUnderFeet)
    {
        if (markerUnderFeet == null)
        {
            _armed = true;
            return null;
        }
        if (!_armed) return null;
        _armed = false;
        return markerUnderFeet;
    }
}
