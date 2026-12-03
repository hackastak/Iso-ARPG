using Game.Core;
using Game.Core.Tiles;
using Game.Data;
using Godot;

namespace Game.Nodes.Visual;

/// <summary>
/// A map prop or large object built from a <see cref="PropData"/>: a static body on the world layer with the given
/// footprint, the sprite placed by its Gridwright anchor, an optional animation, and its shadow under everything
/// (z_index -5). The node's origin is the middle of the footprint, which is also its Y-sort point.
/// </summary>
public partial class PropInstance : StaticBody2D
{
    private const int ShadowZ = -5;

    private Sprite2D? _sprite;
    private PropData? _data;
    private float _time;

    /// <summary>Builds the node. <paramref name="footprint"/> is the blocking outline relative to the origin.</summary>
    public static PropInstance Create(PropData data, int cols, int rows, Vector2[] footprint)
    {
        var p = new PropInstance
        {
            _data = data,
            CollisionLayer = CollisionLayers.World,
            CollisionMask = 0,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        p.AddChild(new CollisionPolygon2D { Name = "Footprint", Polygon = footprint });

        if (data.Shadow != null)
        {
            System.Numerics.Vector2 so = GridwrightPlacement.SpriteOffset(data.ShadowAnchor.ToNumerics(), cols, rows);
            p.AddChild(new Sprite2D
            {
                Name = "Shadow",
                Texture = data.Shadow,
                Centered = false,
                Offset = so.ToGodot(),
                Modulate = new Color(1, 1, 1, data.ShadowOpacity),
                ZIndex = ShadowZ,
            });
        }
        System.Numerics.Vector2 o = GridwrightPlacement.SpriteOffset(data.Anchor.ToNumerics(), cols, rows);
        p._sprite = new Sprite2D
        {
            Name = "Sprite",
            Texture = data.Frames.Count > 0 ? data.Frames[0] : data.Texture,
            Centered = false,
            Offset = o.ToGodot(),
        };
        p.AddChild(p._sprite);
        p.SetProcess(data.Frames.Count > 1 && data.Fps > 0f);
        return p;
    }

    public override void _Process(double delta)
    {
        if (_data == null || _sprite == null || _data.Frames.Count < 2) return;
        _time += (float)delta;
        int f = (int)(_time * _data.Fps) % _data.Frames.Count;
        _sprite.Texture = _data.Frames[f];
    }
}
