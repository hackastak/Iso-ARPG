using System.Collections.Generic;
using Game.Core;
using Godot;

namespace Game.Nodes.Pointer;

/// <summary>
/// The little ground feedback for a click: a ring (squashed onto the ground plane like everything else) that shrinks
/// toward the spot and fades out in about half a second. Engine-drawn, no art. Several can be alive at once (a held
/// button drops one every so often). Lives in the level, under characters and over the floor and shadows.
/// </summary>
public partial class ClickMarker : Node2D
{
    /// <summary>Seconds a ring lasts.</summary>
    [Export(PropertyHint.Range, "0.1,2,0.05")] public float Lifetime { get; set; } = 0.55f;
    [Export(PropertyHint.Range, "4,64,1")] public float StartRadius { get; set; } = 22f;
    [Export(PropertyHint.Range, "2,64,1")] public float EndRadius { get; set; } = 9f;

    public static readonly Color GroundColor = new(1f, 0.95f, 0.65f);
    public static readonly Color AttackColor = new(1f, 0.35f, 0.3f);
    public static readonly Color UseColor = new(0.55f, 0.85f, 1f);

    private struct Ring
    {
        public Vector2 Position;
        public Color Color;
        public float Age;
    }

    private readonly List<Ring> _rings = new();

    public int Count => _rings.Count;

    public override void _Ready()
    {
        // Above the floor, decks and shadows, below everything that stands (those sit at z 0 and Y-sort).
        ZIndex = -3;
        TopLevel = true; // positions are world positions whatever this node's parent does
    }

    /// <summary>Drops a ring at a world position.</summary>
    public void Spawn(Vector2 world, Color color)
    {
        _rings.Add(new Ring { Position = world, Color = color, Age = 0f });
        if (_rings.Count > 6) _rings.RemoveAt(0);
        QueueRedraw();
    }

    public void Clear()
    {
        if (_rings.Count == 0) return;
        _rings.Clear();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_rings.Count == 0) return;
        float dt = (float)delta;
        for (int i = _rings.Count - 1; i >= 0; i--)
        {
            Ring r = _rings[i];
            r.Age += dt;
            if (r.Age >= Lifetime) _rings.RemoveAt(i);
            else _rings[i] = r;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (Ring r in _rings)
        {
            float t = Mathf.Clamp(r.Age / Lifetime, 0f, 1f);
            float ease = 1f - (1f - t) * (1f - t);
            float radius = Mathf.Lerp(StartRadius, EndRadius, ease);
            float alpha = 1f - t;
            DrawSetTransform(r.Position, 0f, new Vector2(1f, IsoMath.DefaultYScale));
            DrawArc(Vector2.Zero, radius, 0f, Mathf.Tau, 28, new Color(r.Color, 0.9f * alpha), 2.5f, true);
            DrawArc(Vector2.Zero, radius * 0.45f, 0f, Mathf.Tau, 16, new Color(r.Color, 0.5f * alpha), 1.5f, true);
        }
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
