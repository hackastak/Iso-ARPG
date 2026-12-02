using System;
using System.Numerics;

namespace Game.Core;

/// <summary>How WASD / stick input is turned into a movement direction.</summary>
public enum IsoMoveMode
{
    /// <summary>
    /// Input is interpreted in screen space (W = straight up the screen, D = straight right),
    /// normalized, then the vertical component is squashed by the iso Y scale (0.5 for 2:1 tiles).
    /// Most common ARPG convention.
    /// </summary>
    ScreenSpace = 0,

    /// <summary>
    /// Input is interpreted on the isometric ground grid (W = grid "north" = up-right on screen,
    /// D = grid "east" = down-right on screen). Ground speed is constant; screen speed varies by direction.
    /// </summary>
    IsoAxis = 1,
}

/// <summary>
/// Pure isometric math for 2:1 tiles (default 64x32). No engine dependency.
/// Conventions: +X is right, +Y is DOWN (same as Godot's 2D screen space).
/// </summary>
public static class IsoMath
{
    public const float TileWidth = 64f;
    public const float TileHeight = 32f;

    /// <summary>Vertical squash of the ground plane (TileHeight / TileWidth = 0.5).</summary>
    public const float DefaultYScale = TileHeight / TileWidth;

    private static readonly float InvSqrt2 = 1f / MathF.Sqrt(2f);

    /// <summary>Grid-space cell coordinates to screen pixels (tile centre-to-centre projection).</summary>
    public static Vector2 GridToScreen(Vector2 grid, float tileWidth = TileWidth, float tileHeight = TileHeight)
        => new((grid.X - grid.Y) * tileWidth * 0.5f, (grid.X + grid.Y) * tileHeight * 0.5f);

    /// <summary>Inverse of <see cref="GridToScreen"/>.</summary>
    public static Vector2 ScreenToGrid(Vector2 screen, float tileWidth = TileWidth, float tileHeight = TileHeight)
    {
        float a = screen.X / (tileWidth * 0.5f);   // x - y
        float b = screen.Y / (tileHeight * 0.5f);  // x + y
        return new Vector2((a + b) * 0.5f, (b - a) * 0.5f);
    }

    /// <summary>
    /// Converts raw input (x: right+, y: down+, e.g. Input.GetVector(left, right, up, down))
    /// into a screen-space movement direction. Result length is at most 1 (multiply by speed).
    /// </summary>
    public static Vector2 MoveDirection(Vector2 input, IsoMoveMode mode, float yScale = DefaultYScale)
    {
        if (input.LengthSquared() < 1e-8f)
            return Vector2.Zero;

        Vector2 n = Vector2.Normalize(input);
        switch (mode)
        {
            case IsoMoveMode.IsoAxis:
                // Project the unit grid direction onto the screen; 1/sqrt(2) keeps the fastest
                // direction (horizontal on screen) at length 1.
                return new Vector2((n.X - n.Y) * InvSqrt2, (n.X + n.Y) * yScale * InvSqrt2);
            case IsoMoveMode.ScreenSpace:
            default:
                return new Vector2(n.X, n.Y * yScale);
        }
    }

    /// <summary>
    /// Undoes the vertical squash so a ground-plane velocity becomes the direction the character
    /// visually travels in (used to pick which sprite direction to show).
    /// </summary>
    public static Vector2 GroundToPerceived(Vector2 groundVelocity, float yScale = DefaultYScale)
        => new(groundVelocity.X, yScale > 1e-6f ? groundVelocity.Y / yScale : groundVelocity.Y);

    /// <summary>
    /// 8-direction index of a screen-space vector. 0 = East, then clockwise on screen (y down):
    /// 0 E, 1 SE, 2 S, 3 SW, 4 W, 5 NW, 6 N, 7 NE. Returns <paramref name="fallback"/> for a zero vector.
    /// </summary>
    public static int DirectionIndex(Vector2 v, int fallback = 2)
    {
        if (v.LengthSquared() < 1e-8f)
            return fallback;

        float angle = MathF.Atan2(v.Y, v.X); // -PI..PI, 0 = East, +PI/2 = South (y down)
        int idx = (int)MathF.Round(angle / (MathF.PI / 4f));
        return ((idx % 8) + 8) % 8;
    }

    /// <summary>Unit screen-space vector for a direction index (inverse of <see cref="DirectionIndex"/>).</summary>
    public static Vector2 DirectionVector(int index)
    {
        float angle = (((index % 8) + 8) % 8) * (MathF.PI / 4f);
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }
}
