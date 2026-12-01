using Game.Core;
using Godot;

namespace Game.Nodes;

/// <summary>
/// Thin Godot adapter: reads input, asks <see cref="IsoMath"/> for a direction, moves the body.
/// Node origin is at the character's feet (Y-sort friendly).
/// </summary>
public partial class Player : CharacterBody2D
{
    [Signal] public delegate void FacingChangedEventHandler(int index);

    /// <summary>ScreenSpace: WASD = screen directions with vertical speed halved.
    /// IsoAxis: WASD follows the isometric ground axes (W = up-right on screen).</summary>
    [Export] public IsoMoveMode MoveMode { get; set; } = IsoMoveMode.ScreenSpace;

    /// <summary>Top speed in pixels/second along the fastest screen direction.</summary>
    [Export(PropertyHint.Range, "0,1000,1,or_greater")] public float Speed { get; set; } = 220f;

    [Export(PropertyHint.Range, "0,10000,1,or_greater")] public float Acceleration { get; set; } = 1800f;
    [Export(PropertyHint.Range, "0,10000,1,or_greater")] public float Friction { get; set; } = 1500f;

    /// <summary>Vertical squash of the ground plane. 0.5 matches 2:1 (64x32) tiles.</summary>
    [Export(PropertyHint.Range, "0.1,1,0.01")] public float VerticalScale { get; set; } = IsoMath.DefaultYScale;

    /// <summary>Current 8-direction facing: 0 E, 1 SE, 2 S, 3 SW, 4 W, 5 NW, 6 N, 7 NE.</summary>
    public int FacingIndex { get; private set; } = 2;

    private Node2D? _facingMarker;

    public override void _Ready()
    {
        _facingMarker = GetNodeOrNull<Node2D>("Visual/FacingMarker");
        UpdateMarker();
    }

    public override void _PhysicsProcess(double delta)
    {
        Vector2 input = Input.GetVector("move_left", "move_right", "move_up", "move_down");
        System.Numerics.Vector2 dir = IsoMath.MoveDirection(
            new System.Numerics.Vector2(input.X, input.Y), MoveMode, VerticalScale);

        Vector2 target = new Vector2(dir.X, dir.Y) * Speed;
        float rate = input.LengthSquared() > 0.0001f ? Acceleration : Friction;
        Velocity = Velocity.MoveToward(target, rate * (float)delta);
        MoveAndSlide();

        if (dir != System.Numerics.Vector2.Zero)
        {
            System.Numerics.Vector2 seen = IsoMath.GroundToPerceived(dir, VerticalScale);
            int idx = IsoMath.DirectionIndex(seen, FacingIndex);
            if (idx != FacingIndex)
            {
                FacingIndex = idx;
                UpdateMarker();
                EmitSignal(SignalName.FacingChanged, idx);
            }
        }
    }

    private void UpdateMarker()
    {
        if (_facingMarker == null) return;
        System.Numerics.Vector2 d = IsoMath.DirectionVector(FacingIndex);
        // Marker sits on the ground ring around the feet, so squash Y like the ground plane.
        _facingMarker.Position = new Vector2(d.X * 16f, d.Y * 16f * VerticalScale);
    }
}
