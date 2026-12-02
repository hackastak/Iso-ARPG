namespace Game.Nodes;

/// <summary>Conversions between Godot and System.Numerics vectors (the core is engine-free).</summary>
public static class VectorExt
{
    public static Godot.Vector2 ToGodot(this System.Numerics.Vector2 v) => new(v.X, v.Y);
    public static System.Numerics.Vector2 ToNumerics(this Godot.Vector2 v) => new(v.X, v.Y);

    public static Godot.Vector2[] ToGodot(this System.Numerics.Vector2[] pts)
    {
        var r = new Godot.Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++) r[i] = new Godot.Vector2(pts[i].X, pts[i].Y);
        return r;
    }
}
