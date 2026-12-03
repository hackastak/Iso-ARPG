using System.Numerics;

namespace Game.Core.Tiles;

/// <summary>
/// Placing Gridwright object sprites (trees, props, buildings) on our grid. Gridwright's isometric.json gives every
/// sprite an anchor: the pixel of the sprite that goes on the back (top) corner of its footprint's first cell, at
/// ground height. Our objects are positioned and Y-sorted at the middle of their footprint
/// (<see cref="MapData.ObjectCenter"/>), so the sprite's top-left corner sits at <see cref="SpriteOffset"/> from there.
/// All values in world pixels (use 2x anchors with the 2x art and 64x32 tiles).
/// </summary>
public static class GridwrightPlacement
{
    /// <summary>
    /// Top-left of the sprite relative to the footprint middle, for a footprint of <paramref name="cols"/> x
    /// <paramref name="rows"/> cells (grid x by grid y).
    /// </summary>
    public static Vector2 SpriteOffset(Vector2 anchor, int cols, int rows)
    {
        // Back corner of the first cell = its centre minus half a tile height; the footprint middle is at grid
        // ((cols-1)/2, (rows-1)/2) from that cell's centre.
        Vector2 backCornerFromMiddle = IsoMath.GridToScreen(new Vector2(-(cols - 1) * 0.5f, -(rows - 1) * 0.5f))
                                       - new Vector2(0f, IsoMath.TileHeight * 0.5f);
        return backCornerFromMiddle - anchor;
    }
}
