using Godot;

namespace Game.Nodes.Quests;

/// <summary>The bobbing diamond above the objective: gold on a target, light blue on an exit towards it. Drawn above everything.</summary>
public partial class ObjectiveMarker : Node2D
{
    public bool Exit
    {
        get => _exit;
        set
        {
            if (_exit == value) return;
            _exit = value;
            QueueRedraw();
        }
    }

    private bool _exit;
    private float _time;

    public override void _Ready()
    {
        ZAsRelative = false;
        ZIndex = 400; // over the y-sorted level, under the combat effects (900)
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float bob = Mathf.Sin(_time * 3.2f) * 4f;
        Color fill = _exit ? new Color(0.55f, 0.85f, 1f) : new Color(1f, 0.85f, 0.3f);
        var diamond = new[] { new Vector2(0, -11 + bob), new Vector2(8, 0 + bob), new Vector2(0, 11 + bob), new Vector2(-8, 0 + bob) };
        var tip = new[] { new Vector2(-4, 16 + bob), new Vector2(4, 16 + bob), new Vector2(0, 22 + bob) };
        DrawColoredPolygon(diamond, fill);
        DrawColoredPolygon(tip, fill);
        DrawPolyline(new[] { diamond[0], diamond[1], diamond[2], diamond[3], diamond[0] }, new Color(0.1f, 0.07f, 0.03f), 2f);
        DrawPolyline(new[] { tip[0], tip[1], tip[2], tip[0] }, new Color(0.1f, 0.07f, 0.03f), 1.5f);
    }
}
