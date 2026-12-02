using Godot;

namespace Game.Nodes.Combat;

/// <summary>A floating number that rises, fades and frees itself. Spawned by <see cref="CombatFx"/>.</summary>
public partial class DamageNumber : Node2D
{
    public static DamageNumber Create(string text, Color color, float rise, float lifetime, int fontSize)
    {
        var n = new DamageNumber { ZIndex = 500 };
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Size = new Vector2(80, 24),
            Position = new Vector2(-40, -12),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings
            {
                FontSize = fontSize,
                FontColor = color,
                OutlineSize = 4,
                OutlineColor = new Color(0, 0, 0, 0.85f),
            },
        };
        n.AddChild(label);
        n._rise = rise;
        n._lifetime = lifetime;
        return n;
    }

    private float _rise = 28f;
    private float _lifetime = 0.7f;

    public override void _Ready()
    {
        Tween t = CreateTween();
        t.SetParallel();
        t.TweenProperty(this, Node2D.PropertyName.Position.ToString(), Position + new Vector2(0, -_rise), _lifetime)
         .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        t.TweenProperty(this, CanvasItem.PropertyName.Modulate.ToString(), new Color(1, 1, 1, 0), _lifetime * 0.5f)
         .SetDelay(_lifetime * 0.5f);
        t.Chain().TweenCallback(Callable.From(QueueFree));
    }
}
