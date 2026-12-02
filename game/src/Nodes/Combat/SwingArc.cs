using Game.Core;
using Game.Core.Combat;
using Godot;

namespace Game.Nodes.Combat;

/// <summary>
/// Placeholder attack visual: a ground-plane arc drawn with _Draw. Startup shows a faint outline (the telegraph),
/// Active is a solid flash, Recovery fades out. Call <see cref="Display"/> every tick from the owner.
/// </summary>
public partial class SwingArc : Node2D
{
    [Export] public Color Color { get; set; } = new(1f, 0.95f, 0.7f, 0.85f);
    [Export] public Color TelegraphColor { get; set; } = new(1f, 0.3f, 0.2f, 0.35f);
    [Export(PropertyHint.Range, "0,64,1")] public float InnerRadius { get; set; } = 8f;

    private AttackPhase _phase;
    private float _progress;
    private System.Numerics.Vector2 _facing = new(0, 1);
    private float _outer = 40f;
    private float _arcDegrees = 110f;

    // No ZIndex here on purpose: a z_index would lift the arc above walls that should hide it. It draws after the
    // owner's Visual (tree order), so it is on top of its own body and Y-sorts with it.

    public void Display(AttackPhase phase, float progress, System.Numerics.Vector2 facing, float outerRadius, float arcDegrees)
    {
        if (phase == AttackPhase.None && _phase == AttackPhase.None) return;
        _phase = phase;
        _progress = Mathf.Clamp(progress, 0f, 1f);
        _facing = facing;
        _outer = outerRadius;
        _arcDegrees = arcDegrees;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_phase == AttackPhase.None) return;
        Vector2[] pts = GroundShapes.Arc(_facing, InnerRadius, _outer, _arcDegrees, IsoMath.DefaultYScale).ToGodot();
        switch (_phase)
        {
            case AttackPhase.Startup:
            {
                var outline = new Vector2[pts.Length + 1];
                pts.CopyTo(outline, 0);
                outline[^1] = pts[0];
                Color c = TelegraphColor;
                DrawPolyline(outline, c with { A = c.A * (0.4f + 0.6f * _progress) }, 1.5f);
                break;
            }
            case AttackPhase.Active:
                DrawColoredPolygon(pts, Color);
                break;
            case AttackPhase.Recovery:
                DrawColoredPolygon(pts, Color with { A = Color.A * (1f - _progress) * 0.6f });
                break;
        }
    }
}
