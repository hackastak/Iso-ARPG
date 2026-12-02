using Game.Core;
using Game.Core.Combat;
using Godot;

namespace Game.Nodes.Combat;

/// <summary>Builds the generated collision shapes for hit/hurt areas.</summary>
public static class CombatShapes
{
    public const string ShapeNodeName = "Shape";

    /// <summary>
    /// Makes sure <paramref name="area"/> has a child CollisionShape2D called "Shape" holding a ground-plane ellipse
    /// of <paramref name="radius"/> (a convex polygon, so no non-uniform scaling is involved).
    /// </summary>
    public static void EnsureEllipse(Area2D area, float radius)
    {
        var shapeNode = area.GetNodeOrNull<CollisionShape2D>(ShapeNodeName);
        if (shapeNode == null)
        {
            shapeNode = new CollisionShape2D { Name = ShapeNodeName };
            area.AddChild(shapeNode);
        }
        shapeNode.Shape = new ConvexPolygonShape2D
        {
            Points = GroundShapes.Ellipse(Mathf.Max(1f, radius), IsoMath.DefaultYScale, 16).ToGodot(),
        };
    }
}
