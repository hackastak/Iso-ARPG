using System;
using System.Collections.Generic;

namespace Game.Core.Crafting;

/// <summary>A crafting station in the world: its id, its ground position (px, the foot point) and how close you must be.</summary>
public readonly record struct StationSpot(string StationId, float X, float Y, float Radius);

/// <summary>"Near a station" checks. Distances are on the ground, so the iso 2:1 squash is undone like item pickup does.</summary>
public static class StationProximity
{
    /// <summary>Ground distance in px between two screen points (the vertical difference counts double).</summary>
    public static float GroundDistance(float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = (by - ay) * 2f;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The ids of every station within its own radius of the player's feet. Stations without an id are ignored.</summary>
    public static HashSet<string> Near(float footX, float footY, IEnumerable<StationSpot> spots)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (StationSpot s in spots)
        {
            if (string.IsNullOrWhiteSpace(s.StationId)) continue;
            if (GroundDistance(footX, footY, s.X, s.Y) <= s.Radius) ids.Add(s.StationId.Trim());
        }
        return ids;
    }
}
