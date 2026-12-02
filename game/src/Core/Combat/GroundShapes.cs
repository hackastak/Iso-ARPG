using System;
using System.Numerics;

namespace Game.Core.Combat;

/// <summary>Polygon outlines on the iso ground plane (used for hit/hurt areas and swing visuals).</summary>
public static class GroundShapes
{
    /// <summary>
    /// A circle of <paramref name="radius"/> on the ground plane, squashed vertically by <paramref name="yScale"/>
    /// (so an ellipse on screen), centred on <paramref name="centre"/>. Clockwise on screen, starting East.
    /// </summary>
    public static Vector2[] Ellipse(float radius, float yScale = IsoMath.DefaultYScale, int segments = 16, Vector2 centre = default)
    {
        segments = Math.Max(3, segments);
        var pts = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float a = i * MathF.Tau / segments;
            pts[i] = centre + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius * yScale);
        }
        return pts;
    }

    /// <summary>
    /// A ring sector ("swing arc") on the ground plane around the origin, facing <paramref name="facing"/>
    /// (a perceived screen direction, e.g. <see cref="IsoMath.DirectionVector"/>). Outer edge first, then inner edge
    /// back, so the result is a simple polygon.
    /// </summary>
    public static Vector2[] Arc(Vector2 facing, float innerRadius, float outerRadius, float arcDegrees,
                                float yScale = IsoMath.DefaultYScale, int segments = 12)
    {
        segments = Math.Max(2, segments);
        float centreAngle = facing.LengthSquared() > 1e-8f ? MathF.Atan2(facing.Y, facing.X) : MathF.PI / 2f;
        float half = Math.Clamp(arcDegrees, 1f, 360f) * MathF.PI / 360f;
        var pts = new Vector2[(segments + 1) * 2];
        for (int i = 0; i <= segments; i++)
        {
            float a = centreAngle - half + 2f * half * i / segments;
            pts[i] = new Vector2(MathF.Cos(a) * outerRadius, MathF.Sin(a) * outerRadius * yScale);
            float b = centreAngle + half - 2f * half * i / segments;
            pts[segments + 1 + i] = new Vector2(MathF.Cos(b) * innerRadius, MathF.Sin(b) * innerRadius * yScale);
        }
        return pts;
    }
}
