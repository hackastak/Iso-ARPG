using Godot;

namespace Game.Nodes;

/// <summary>Smooth-follow camera with mouse-wheel zoom (clamped).</summary>
public partial class CameraRig : Camera2D
{
    /// <summary>Node to follow. If unset, the first node in group "player" is used.</summary>
    [Export] public Node2D? Target { get; set; }

    [Export(PropertyHint.Range, "0.1,4,0.05")] public float MinZoom { get; set; } = 0.5f;
    [Export(PropertyHint.Range, "0.1,8,0.05")] public float MaxZoom { get; set; } = 3.0f;
    [Export(PropertyHint.Range, "0.01,1,0.01")] public float ZoomStep { get; set; } = 0.1f;
    [Export(PropertyHint.Range, "1,30,0.5")] public float ZoomSmoothing { get; set; } = 12f;

    private float _targetZoom = 1f;

    public override void _Ready()
    {
        Target ??= GetTree().GetFirstNodeInGroup("player") as Node2D;
        _targetZoom = Mathf.Clamp(Zoom.X, MinZoom, MaxZoom);
        PositionSmoothingEnabled = true;
        if (Target != null)
            GlobalPosition = Target.GlobalPosition;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true } mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp)
                SetZoomTarget(_targetZoom * (1f + ZoomStep));
            else if (mb.ButtonIndex == MouseButton.WheelDown)
                SetZoomTarget(_targetZoom / (1f + ZoomStep));
        }
    }

    public override void _Process(double delta)
    {
        if (Target != null && IsInstanceValid(Target))
            GlobalPosition = Target.GlobalPosition;

        float z = Mathf.Lerp(Zoom.X, _targetZoom, 1f - Mathf.Exp(-ZoomSmoothing * (float)delta));
        Zoom = new Vector2(z, z);
    }

    /// <summary>Jumps to a zoom level immediately (no smoothing). Used by debug tooling.</summary>
    public void SetZoomImmediate(float z)
    {
        _targetZoom = Mathf.Clamp(z, MinZoom, MaxZoom);
        Zoom = new Vector2(_targetZoom, _targetZoom);
    }

    private void SetZoomTarget(float z) => _targetZoom = Mathf.Clamp(z, MinZoom, MaxZoom);
}
