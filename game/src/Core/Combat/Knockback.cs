using System;
using System.Numerics;

namespace Game.Core.Combat;

/// <summary>
/// Knockback as its own velocity component that decays linearly to zero, added on top of normal movement so the
/// movement acceleration can't instantly cancel it.
/// </summary>
public struct Knockback
{
    public Vector2 Velocity;

    /// <summary>
    /// Initial knockback velocity: <paramref name="direction"/> (screen space, any length) * force * (1 - resistance).
    /// Resistance is clamped to 0..1 (1 = immune). The vertical component is squashed by
    /// <paramref name="yScale"/> so knockback travels along the iso ground plane.
    /// </summary>
    public static Vector2 Compute(Vector2 direction, float force, float resistance, float yScale = IsoMath.DefaultYScale)
    {
        if (direction.LengthSquared() < 1e-8f || !(force > 0f)) return Vector2.Zero;
        float r = Math.Clamp(float.IsNaN(resistance) ? 0f : resistance, 0f, 1f);
        // Work on the ground plane: unsquash, normalise, scale, squash again.
        Vector2 ground = Vector2.Normalize(IsoMath.GroundToPerceived(direction, yScale));
        Vector2 v = ground * force * (1f - r);
        return new Vector2(v.X, v.Y * yScale);
    }

    /// <summary>Replaces the current knockback (hits don't stack into absurd speeds).</summary>
    public void Apply(Vector2 direction, float force, float resistance, float yScale = IsoMath.DefaultYScale)
        => Velocity = Compute(direction, force, resistance, yScale);

    /// <summary>Linear deceleration toward zero at <paramref name="deceleration"/> px/s².</summary>
    public void Tick(float dt, float deceleration)
    {
        float len = Velocity.Length();
        if (len < 1e-4f) { Velocity = Vector2.Zero; return; }
        float next = MathF.Max(0f, len - MathF.Max(0f, deceleration) * dt);
        Velocity = next <= 0f ? Vector2.Zero : Velocity * (next / len);
    }

    public bool IsActive => Velocity.LengthSquared() > 1f;
}
