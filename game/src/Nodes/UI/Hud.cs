using Game.Nodes.Combat;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// Minimal HUD (built in code, no theme): player health bar top-left, and a "you died" panel with restart on R.
/// </summary>
public partial class Hud : CanvasLayer
{
    [Export] public Player? Player { get; set; }
    [Export] public Vector2 BarSize { get; set; } = new(220, 16);
    [Export] public Color BarColor { get; set; } = new(0.78f, 0.12f, 0.12f);

    private ColorRect? _fill;
    private Label? _text;
    private Control? _gameOver;
    private bool _dead;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        BuildUi();
        Player ??= GetTree().GetFirstNodeInGroup("player") as Player;
        if (Player?.Health is Health h)
        {
            h.HealthChanged += OnHealthChanged;
            OnHealthChanged(h.Current, h.Max);
        }
        if (Player != null) Player.Died += OnPlayerDied;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_dead || !@event.IsActionPressed(InputSetup.Restart)) return;
        GetViewport().SetInputAsHandled();
        Engine.TimeScale = 1.0;
        GetTree().ReloadCurrentScene();
    }

    private void OnHealthChanged(float current, float max)
    {
        if (_fill != null) _fill.Size = new Vector2(BarSize.X * Mathf.Clamp(current / Mathf.Max(1f, max), 0f, 1f), BarSize.Y);
        if (_text != null) _text.Text = $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
    }

    private void OnPlayerDied()
    {
        _dead = true;
        if (_gameOver != null) _gameOver.Visible = true;
    }

    private void BuildUi()
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var back = new ColorRect
        {
            Color = new Color(0, 0, 0, 0.6f),
            Position = new Vector2(16, 16),
            Size = BarSize + new Vector2(4, 4),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        root.AddChild(back);
        _fill = new ColorRect
        {
            Color = BarColor,
            Position = new Vector2(2, 2),
            Size = BarSize,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        back.AddChild(_fill);
        _text = new Label
        {
            Position = Vector2.Zero,
            Size = BarSize + new Vector2(4, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { FontSize = 12, OutlineSize = 3, OutlineColor = Colors.Black },
        };
        back.AddChild(_text);

        var over = new Label
        {
            Text = "You died\nPress R to restart",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings
            {
                FontSize = 36, FontColor = new Color(0.9f, 0.2f, 0.2f), OutlineSize = 8, OutlineColor = Colors.Black,
            },
        };
        over.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(over);
        _gameOver = over;
    }
}
