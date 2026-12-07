using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Game.Core.World;

namespace Game.Core.Quests;

public enum GuideKind
{
    /// <summary>The marker is on the target itself.</summary>
    Target = 0,
    /// <summary>The target is in another area: the marker is on the next exit (<see cref="Guide.Hop"/>) towards it.</summary>
    Exit = 1,
}

/// <summary>Where the marker goes: a world position (pixels, the loaded grid's coordinates) and what it stands for.</summary>
public sealed record Guide(GuideKind Kind, Vector2 World, string TargetArea, Hop? Hop = null);

/// <summary>Finds the marker position for an objective target. Engine-free.</summary>
public static class ObjectiveGuidance
{
    /// <summary>
    /// Where to put the marker for <paramref name="target"/> while the player stands at <paramref name="player"/> (world
    /// pixels) in area <paramref name="current"/>, with <paramref name="loaded"/> areas on the grid.
    /// <list type="bullet">
    /// <item>A cell in a loaded area: the marker is on the cell.</item>
    /// <item>Otherwise the route through the area graph is followed as far as the loaded areas go (a seamless join into
    /// a neighbour that also has the next door is skipped over) and the marker is on that hop's marker cell nearest
    /// the player.</item>
    /// <item>The current area itself with no cell, or no route: null (nothing to point at).</item>
    /// </list>
    /// </summary>
    public static Guide? Locate(ObjectiveTarget target, WorldLayout layout, AreaGraph graph, string current,
        IEnumerable<string> loaded, Vector2 player)
    {
        if (!layout.Contains(target.Area) || !layout.Contains(current)) return null;
        if (target.Cell is { } cell && loaded.Contains(target.Area))
        {
            (int wx, int wy) = layout.ToWorldCell(target.Area, cell.X, cell.Y);
            return new Guide(GuideKind.Target, MapData.CellToWorld(wx, wy), target.Area);
        }
        if (target.Area == current) return null;

        IReadOnlyList<Hop>? route = graph.Route(current, target.Area);
        if (route == null || route.Count == 0) return null;
        Hop? use = null;
        foreach (Hop h in route)
        {
            if (!loaded.Contains(h.From)) break;
            use = h;
        }
        if (use == null) return null;
        IReadOnlyList<(int X, int Y)> cells = layout.MapOf(use.From).ExitCells(use.Marker);
        if (cells.Count == 0) return null;
        Vector2 best = default;
        float bestDist = float.MaxValue;
        foreach ((int x, int y) in cells)
        {
            (int wx, int wy) = layout.ToWorldCell(use.From, x, y);
            Vector2 p = MapData.CellToWorld(wx, wy);
            float d = Vector2.DistanceSquared(p, player);
            if (d < bestDist) { bestDist = d; best = p; }
        }
        return new Guide(GuideKind.Exit, best, target.Area, use);
    }

    /// <summary>Distance between two world positions in map tiles (iso grid units), for the compass label.</summary>
    public static float TileDistance(Vector2 a, Vector2 b)
        => Vector2.Distance(IsoMath.ScreenToGrid(a), IsoMath.ScreenToGrid(b));

    /// <summary>The compass word for an exit: "Dock", "Door" or "Path".</summary>
    public static string ExitWord(Hop hop) => hop.Kind switch
    {
        HopKind.Dock => "Dock",
        HopKind.Door => "Door",
        _ => "Path",
    };
}

/// <summary>Where an off-screen marker's compass arrow goes: clamped to the viewport edge, with the angle to point at.</summary>
public readonly record struct CompassPoint(Vector2 Position, float Angle, bool OffScreen);

public static class CompassMath
{
    /// <summary>
    /// <paramref name="screen"/> is the marker's position in the viewport (pixels). On screen (inside the viewport
    /// shrunk by <paramref name="margin"/> on every side) it is returned as is. Otherwise the arrow sits where the line
    /// from the viewport centre to the marker crosses that shrunk rectangle, and <see cref="CompassPoint.Angle"/> is the
    /// direction from the centre to the marker in radians (0 = right, +y down, like screen space).
    /// </summary>
    public static CompassPoint Clamp(Vector2 screen, Vector2 viewport, float margin)
    {
        Vector2 center = viewport * 0.5f;
        float hw = Math.Max(1f, center.X - margin), hh = Math.Max(1f, center.Y - margin);
        Vector2 d = screen - center;
        float angle = MathF.Atan2(d.Y, d.X);
        if (MathF.Abs(d.X) <= hw && MathF.Abs(d.Y) <= hh) return new CompassPoint(screen, angle, false);
        float tx = MathF.Abs(d.X) > 1e-4f ? hw / MathF.Abs(d.X) : float.MaxValue;
        float ty = MathF.Abs(d.Y) > 1e-4f ? hh / MathF.Abs(d.Y) : float.MaxValue;
        return new CompassPoint(center + d * MathF.Min(tx, ty), angle, true);
    }
}
