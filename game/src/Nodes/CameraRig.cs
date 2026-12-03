using Game.Core.Combat;
using Godot;

namespace Game.Nodes;

/// <summary>Smooth-follow camera with mouse-wheel zoom (clamped) and trauma-based screen shake (<see cref="AddTrauma"/>).</summary>
public partial class CameraRig : Camera2D
{
    /// <summary>Node to follow. If unset, the first node in group "player" is used.</summary>
    [Export] public Node2D? Target { get; set; }

    [Export(PropertyHint.Range, "0.1,4,0.05")] public float MinZoom { get; set; } = 0.5f;
    [Export(PropertyHint.Range, "0.1,8,0.05")] public float MaxZoom { get; set; } = 3.0f;
    [Export(PropertyHint.Range, "0.01,1,0.01")] public float ZoomStep { get; set; } = 0.1f;
    [Export(PropertyHint.Range, "1,30,0.5")] public float ZoomSmoothing { get; set; } = 12f;

    [ExportGroup("Screen shake")]
    /// <summary>Camera offset in pixels at full trauma (shake = trauma squared).</summary>
    [Export(PropertyHint.Range, "0,64,0.5")] public float ShakeMaxOffset { get; set; } = 9f;
    /// <summary>Trauma lost per second (1.5 = a full-trauma shake lasts about 0.7 s).</summary>
    [Export(PropertyHint.Range, "0.1,10,0.1")] public float TraumaDecay { get; set; } = 1.6f;
    /// <summary>How fast the shake wobbles (noise samples per second).</summary>
    [Export(PropertyHint.Range, "1,100,1")] public float ShakeFrequency { get; set; } = 30f;

    private float _targetZoom = 1f;
    private readonly Trauma _trauma = new();
    private readonly FastNoiseLite _noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 1f };
    private float _shakeTime;

    /// <summary>Jumps to the target with no smoothing (after the player is moved to another area or a loaded position).</summary>
    public void Snap()
    {
        if (Target != null && IsInstanceValid(Target)) GlobalPosition = Target.GlobalPosition;
        ResetSmoothing();
    }

    /// <summary>Adds screen-shake trauma (0..1, clamped).</summary>
    public void AddTrauma(float amount) => _trauma.Add(amount);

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
        UpdateShake(delta);
    }

    private void UpdateShake(double delta)
    {
        // Shake on real time so it keeps going (and decays) during hit-stop, when Engine.TimeScale is tiny.
        float realDt = Engine.TimeScale > 0.0001 ? (float)(delta / Engine.TimeScale) : 0f;
        realDt = Mathf.Min(realDt, 0.1f);
        _trauma.DecayPerSecond = TraumaDecay;
        _trauma.Tick(realDt);
        _shakeTime += realDt * ShakeFrequency;
        float s = _trauma.Shake * ShakeMaxOffset;
        Offset = s <= 0.001f
            ? Vector2.Zero
            : new Vector2(_noise.GetNoise2D(_shakeTime, 0f), _noise.GetNoise2D(0f, _shakeTime + 100f)) * s;
    }

    /// <summary>Jumps to a zoom level immediately (no smoothing). Used by debug tooling.</summary>
    public void SetZoomImmediate(float z)
    {
        _targetZoom = Mathf.Clamp(z, MinZoom, MaxZoom);
        Zoom = new Vector2(_targetZoom, _targetZoom);
    }

    private void SetZoomTarget(float z) => _targetZoom = Mathf.Clamp(z, MinZoom, MaxZoom);
}
