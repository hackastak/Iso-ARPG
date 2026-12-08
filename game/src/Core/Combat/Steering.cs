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

    /// <summary>
    /// Velocity direction (length 1 at most) for walking from <paramref name="from"/> towards <paramref name="to"/> in
    /// the game's movement convention: the ground direction is unit length, then its screen y is squashed by
    /// <paramref name="yScale"/> (full speed horizontally, half vertically). Zero if the points coincide. This is what
    /// enemies use to chase and what click-to-move uses to follow a path.
    /// </summary>
    public static Vector2 GroundMoveDirection(Vector2 from, Vector2 to, float yScale = IsoMath.DefaultYScale)
    {
        Vector2 ground = IsoMath.GroundToPerceived(to - from, yScale);
        float len = ground.Length();
        if (len < 1e-4f) return Vector2.Zero;
        ground /= len;
        return new Vector2(ground.X, ground.Y * yScale);
    }

    /// <summary>Unit vector from <paramref name="from"/> to <paramref name="to"/>, or zero if they coincide.</summary>
    public static Vector2 DirectionTo(Vector2 from, Vector2 to)
    {
        Vector2 d = to - from;
        float len = d.Length();
        return len > 1e-4f ? d / len : Vector2.Zero;
    }

    /// <summary>
    /// Unsticks a mover pressed against a wall or corner. Removes the part of <paramref name="desired"/> (a unit-ish
    /// direction) that pushes into the surface (<paramref name="normal"/> points away from the surface), then adds
    /// a small push away from the surface. If the motion was almost head-on (nothing left to slide along), it
    /// slides along the wall tangent on the side given by <paramref name="side"/> (+1 or -1) instead.
    /// Result is normalised, or zero for a zero input.
    /// </summary>
    public static Vector2 WallSlide(Vector2 desired, Vector2 normal, int side = 1, float awayBias = 0.35f)
    {
        if (desired.LengthSquared() < 1e-8f) return Vector2.Zero;
        if (normal.LengthSquared() < 1e-8f) return Vector2.Normalize(desired);
        Vector2 n = Vector2.Normalize(normal);
        Vector2 d = Vector2.Normalize(desired);
        float into = Vector2.Dot(d, n);
        if (into >= 0f) return d; // already moving away from the wall
        Vector2 slide = d - n * into;
        if (slide.LengthSquared() < 0.04f) // within ~12 degrees of head-on
        {
            var tangent = new Vector2(-n.Y, n.X);
            slide = tangent * (side >= 0 ? 1f : -1f);
        }
        Vector2 result = Vector2.Normalize(slide) + n * awayBias;
        return Vector2.Normalize(result);
    }
}

/// <summary>
/// Notices a mover that is trying to move but isn't getting anywhere (stuck on a corner). Feed it the speed the
/// mover wanted and the speed it actually achieved each tick.
/// </summary>
public sealed class StuckDetector
{
    /// <summary>Stuck when achieved speed is below this fraction of the wanted speed...</summary>
    public float MinProgress { get; set; } = 0.3f;
    /// <summary>...for this many seconds.</summary>
    public float TimeToStuck { get; set; } = 0.25f;
    /// <summary>Ignore wanted speeds below this (px/s); the mover isn't really trying to go anywhere.</summary>
    public float MinWantedSpeed { get; set; } = 10f;

    private float _blocked;
    public bool IsStuck => _blocked >= TimeToStuck;

    public void Tick(float dt, float wantedSpeed, float achievedSpeed)
    {
        if (wantedSpeed < MinWantedSpeed || achievedSpeed >= wantedSpeed * MinProgress) _blocked = 0f;
        else _blocked += dt;
    }

    public void Reset() => _blocked = 0f;
}
