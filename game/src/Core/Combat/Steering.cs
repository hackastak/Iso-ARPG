using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core.Combat;

/// <summary>Small movement helpers for enemies.</summary>
public static class Steering
{
    /// <summary>
    /// Distance measured on the iso ground plane (the screen Y difference is unsquashed by
    /// <paramref name="yScale"/>), so "64 px of range" means the same thing in every direction.
    /// </summary>
    public static float GroundDistance(Vector2 a, Vector2 b, float yScale = IsoMath.DefaultYScale)
        => IsoMath.GroundToPerceived(b - a, yScale).Length();

    /// <summary>
    /// Separation push away from neighbours closer than <paramref name="radius"/> (screen space). Each neighbour
    /// contributes a unit vector weighted by (1 - d / radius); the sum is clamped to length 1. Exact overlaps get a
    /// deterministic sideways push based on their index so they still split up.
    /// </summary>
    public static Vector2 Separation(Vector2 self, IReadOnlyList<Vector2> neighbours, float radius)
    {
        if (!(radius > 0f) || neighbours.Count == 0) return Vector2.Zero;
        Vector2 sum = Vector2.Zero;
        for (int i = 0; i < neighbours.Count; i++)
        {
            Vector2 d = self - neighbours[i];
            float dist = d.Length();
            if (dist >= radius) continue;
            Vector2 dir = dist > 1e-4f ? d / dist : (i % 2 == 0 ? Vector2.UnitX : -Vector2.UnitX);
            sum += dir * (1f - dist / radius);
        }
        float len = sum.Length();
        return len > 1f ? sum / len : sum;
    }

    /// <summary>Unit vector from <paramref name="from"/> to <paramref name="to"/>, or zero if they coincide.</summary>
    public static Vector2 DirectionTo(Vector2 from, Vector2 to)
    {
        Vector2 d = to - from;
        float len = d.Length();
        return len > 1e-4f ? d / len : Vector2.Zero;
    }
}
