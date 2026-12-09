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
    private Vector2 _baseOffset;
    private float _time, _bob, _bobPeriod, _bobPhase;

    /// <summary>Builds the node. <paramref name="footprint"/> is the blocking outline relative to the origin. With
    /// <paramref name="blocking"/> false there is no collision at all (something the player can stand on, like a camp).</summary>
    public static PropInstance Create(PropData data, int cols, int rows, Vector2[] footprint, bool blocking = true)
    {
        var p = new PropInstance
        {
            _data = data,
            CollisionLayer = blocking ? CollisionLayers.World : 0,
            CollisionMask = 0,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        if (blocking) p.AddChild(new CollisionPolygon2D { Name = "Footprint", Polygon = footprint });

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
        p._baseOffset = o.ToGodot();
        p._bob = data.Bob;
        p._bobPeriod = data.BobPeriod > 0f ? data.BobPeriod : 2f / 3f;
        p._sprite = new Sprite2D
        {
            Name = "Sprite",
            Texture = data.Frames.Count > 0 ? data.Frames[0] : data.Texture,
            Centered = false,
            Offset = p._baseOffset,
        };
        p.AddChild(p._sprite);
        p.SetProcess((data.Frames.Count > 1 && data.Fps > 0f) || data.Bob > 0f);
        return p;
    }

    public override void _Ready()
    {
        // Neighbourhood boats don't bob in lockstep.
        _bobPhase = System.MathF.Abs(Position.X * 0.17f + Position.Y * 0.31f);
    }

    public override void _Process(double delta)
    {
        if (_data == null || _sprite == null) return;
        _time += (float)delta;
        if (_data.Frames.Count >= 2 && _data.Fps > 0f)
        {
            int f = (int)(_time * _data.Fps) % _data.Frames.Count;
            _sprite.Texture = _data.Frames[f];
        }
        if (_bob > 0f)
        {
            float wave = System.MathF.Sin((_time / _bobPeriod + _bobPhase) * System.MathF.Tau);
            _sprite.Offset = _baseOffset + new Vector2(0, -_bob * wave);
        }
    }
}
