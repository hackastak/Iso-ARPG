using Game.Core;
using Godot;

namespace Game.Nodes;

/// <summary>Debug floor: draws a 64x32 isometric grid so movement and Y-sort are easy to judge.</summary>
public partial class GroundGrid : Node2D
{
    [Export] public int Radius { get; set; } = 14;
    [Export] public Color FillA { get; set; } = new(0.22f, 0.26f, 0.22f);
    [Export] public Color FillB { get; set; } = new(0.25f, 0.30f, 0.25f);
    [Export] public Color Line { get; set; } = new(0f, 0f, 0f, 0.25f);

    public override void _Draw()
    {
        float hw = IsoMath.TileWidth * 0.5f, hh = IsoMath.TileHeight * 0.5f;
        for (int gx = -Radius; gx <= Radius; gx++)
        for (int gy = -Radius; gy <= Radius; gy++)
        {
            var c = IsoMath.GridToScreen(new System.Numerics.Vector2(gx, gy));
            var centre = new Vector2(c.X, c.Y);
            var pts = new[]
            {
                centre + new Vector2(0, -hh), centre + new Vector2(hw, 0),
                centre + new Vector2(0, hh), centre + new Vector2(-hw, 0),
            };
            DrawColoredPolygon(pts, ((gx + gy) & 1) == 0 ? FillA : FillB);
            DrawPolyline(new[] { pts[0], pts[1], pts[2], pts[3], pts[0] }, Line, 1f);
        }
    }
}
