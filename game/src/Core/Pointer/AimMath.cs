using System.Numerics;

namespace Game.Core.Pointer;

/// <summary>
/// Turns "where the cursor is" into an attack direction. Directions are the same "perceived" screen directions the
/// character sprite and the swing use (unit vectors; the ground plane's vertical squash is undone, see
/// <see cref="IsoMath.GroundToPerceived"/>), so an aim toward a point behaves exactly like walking toward it.
/// The cursor is treated as a point on the ground plane.
/// </summary>
public static class AimMath
{
    /// <summary>Cursors closer than this many ground pixels to the feet give no aim (the direction would be noise).</summary>
    public const float DeadZone = 6f;

    /// <summary>Unit perceived direction from <paramref name="from"/> to <paramref name="to"/> (both screen/world points), or null inside the dead zone.</summary>
    public static Vector2? Direction(Vector2 from, Vector2 to, float yScale = IsoMath.DefaultYScale, float deadZone = DeadZone)
    {
        Vector2 d = IsoMath.GroundToPerceived(to - from, yScale);
        float len = d.Length();
        return len < deadZone || len < 1e-4f ? null : d / len;
    }

    /// <summary>The sprite's 8-way facing (0 E, 1 SE, 2 S, 3 SW, 4 W, 5 NW, 6 N, 7 NE) for an aim direction.</summary>
    public static int FacingIndex(Vector2 aim, int fallback) => IsoMath.DirectionIndex(aim, fallback);

    /// <summary>
    /// What an attack aims along: an explicit request (a click on a target, Shift+click) beats the mouse cursor (when
    /// mouse aim is active and the cursor is outside the dead zone), which beats the current facing.
    /// </summary>
    public static Vector2 Choose(Vector2? requested, Vector2? mouse, int facingIndex)
        => requested ?? mouse ?? IsoMath.DirectionVector(facingIndex);
}
