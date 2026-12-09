using Game.Core.Survival;
using Game.Nodes.Combat;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// Minimal HUD (built in code, no theme): player health bar top-left with the hunger bar under it (colour and label
/// follow the <see cref="HungerLevel"/>; it pulses while starving), a "you died" panel with restart on R,
/// short messages ("Picked up Bread", "Game saved") via <see cref="Message"/>, quest toasts top-right via
/// <see cref="Toast"/>, the tracked objective's line and compass (<see cref="ObjectiveHud"/>), a controls hint, the <see cref="InventoryPanel"/> (I), the <see cref="CraftingPanel"/> (C) and the <see cref="JournalPanel"/> (J) and the <see cref="DialoguePanel"/> (conversations).
/// </summary>
public partial class Hud : CanvasLayer
{
    [Export] public Player? Player { get; set; }
    [Export] public Vector2 BarSize { get; set; } = new(220, 16);
    [Export] public Color BarColor { get; set; } = new(0.78f, 0.12f, 0.12f);
    /// <summary>Seconds a message stays on screen.</summary>
    [Export(PropertyHint.Range, "0.5,10,0.1")] public float MessageTime { get; set; } = 2.2f;
    [Export] public bool ShowControlsHint { get; set; } = true;
    /// <summary>Size of the hunger bar under the health bar.</summary>
    [Export] public Vector2 HungerBarSize { get; set; } = new(220, 12);
    [Export] public Color HungerFedColor { get; set; } = new(0.72f, 0.55f, 0.24f);
    [Export] public Color HungerWellFedColor { get; set; } = new(0.88f, 0.72f, 0.28f);
    [Export] public Color HungerPeckishColor { get; set; } = new(0.92f, 0.82f, 0.3f);
    [Export] public Color HungerHungryColor { get; set; } = new(0.95f, 0.5f, 0.15f);
    [Export] public Color HungerStarvingColor { get; set; } = new(0.85f, 0.14f, 0.1f);

    private static Hud? _instance;

    /// <summary>Shows a short message near the bottom of the screen (no-op if there is no HUD).</summary>
    public static void Message(string text) => _instance?.ShowMessage(text);

    /// <summary>Seconds a toast stays before fading.</summary>
    [Export(PropertyHint.Range, "0.5,15,0.1")] public float ToastTime { get; set; } = 3.5f;
    private const int MaxToasts = 4;

    /// <summary>Adds a small toast top-right (quest started / progress / complete); stacks, oldest on top.</summary>
    public static void Toast(string text) => _instance?.ShowToast(text);

    private VBoxContainer? _toasts;

    private ColorRect? _fill;
    private Label? _text;
    private ColorRect? _hungerBack;
    private ColorRect? _hungerFill;
    private Label? _hungerText;
    private Tween? _hungerPulse;
    private Control? _gameOver;
    private bool _dead;
    private Label? _message;
    private Tween? _messageTween;

    public override void _EnterTree() => _instance = this;

    public override void _ExitTree()
    {
        if (_instance == this) _instance = null;
    }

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
        if (Player?.Hunger is { } hunger)
        {
            hunger.Changed += OnHungerChanged;
            OnHungerChanged(hunger.Current, hunger.Max, hunger.Level);
        }
        else if (_hungerBack != null) _hungerBack.Visible = false; // a scene without a Hunger node
    }

    public void ShowMessage(string text)
    {
        if (_message == null) return;
        _message.Text = text;
        _message.Modulate = Colors.White;
        _messageTween?.Kill();
        _messageTween = CreateTween();
        _messageTween.TweenInterval(MessageTime);
        _messageTween.TweenProperty(_message, CanvasItem.PropertyName.Modulate.ToString(), new Color(1, 1, 1, 0), 0.4f);
    }

    public void ShowToast(string text)
    {
        if (_toasts == null) return;
        while (_toasts.GetChildCount() >= MaxToasts)
        {
            Node old = _toasts.GetChild(0);
            _toasts.RemoveChild(old);
            old.QueueFree();
        }
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings
            {
                FontSize = 14, FontColor = new Color(1f, 0.88f, 0.6f), OutlineSize = 4, OutlineColor = Colors.Black,
            },
        };
        _toasts.AddChild(label);
        Tween t = label.CreateTween();
        t.TweenInterval(ToastTime);
        t.TweenProperty(label, CanvasItem.PropertyName.Modulate.ToString(), new Color(1, 1, 1, 0), 0.5f);
        t.TweenCallback(Callable.From(label.QueueFree));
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

    private void OnHungerChanged(float current, float max, HungerLevel level)
    {
        if (_hungerFill == null || _hungerText == null) return;
        _hungerFill.Size = new Vector2(HungerBarSize.X * Mathf.Clamp(current / Mathf.Max(1f, max), 0f, 1f), HungerBarSize.Y);
        _hungerFill.Color = level switch
        {
            HungerLevel.WellFed => HungerWellFedColor,
            HungerLevel.Fed => HungerFedColor,
            HungerLevel.Peckish => HungerPeckishColor,
            HungerLevel.Hungry => HungerHungryColor,
            _ => HungerStarvingColor,
        };
        _hungerText.Text = level >= HungerLevel.Peckish
            ? $"{HungerText.LevelName(level)}  {HungerText.Meter(current, max)}"
            : $"Hunger  {HungerText.Meter(current, max)}";
        // Starving: the whole bar pulses until you eat.
        if (level == HungerLevel.Starving && _hungerPulse == null && _hungerBack != null)
        {
            _hungerPulse = CreateTween().SetLoops();
            _hungerPulse.TweenProperty(_hungerBack, CanvasItem.PropertyName.Modulate.ToString(), new Color(1, 1, 1, 0.45f), 0.45f);
            _hungerPulse.TweenProperty(_hungerBack, CanvasItem.PropertyName.Modulate.ToString(), Colors.White, 0.45f);
        }
        else if (level != HungerLevel.Starving && _hungerPulse != null)
        {
            _hungerPulse.Kill();
            _hungerPulse = null;
            if (_hungerBack != null) _hungerBack.Modulate = Colors.White;
        }
    }

    private void OnPlayerDied()
    {
        _dead = true;
        if (_gameOver is Label over && Player?.Hunger is { DiedOfStarvation: true }) over.Text = "You starved\nPress R to restart";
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

        // Hunger bar, just under the health bar; colour, label and pulse are set in OnHungerChanged.
        _hungerBack = new ColorRect
        {
            Color = new Color(0, 0, 0, 0.6f),
            Position = new Vector2(16, 16 + BarSize.Y + 8),
            Size = HungerBarSize + new Vector2(4, 4),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        root.AddChild(_hungerBack);
        _hungerFill = new ColorRect
        {
            Color = HungerFedColor,
            Position = new Vector2(2, 2),
            Size = HungerBarSize,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _hungerBack.AddChild(_hungerFill);
        _hungerText = new Label
        {
            Position = Vector2.Zero,
            Size = HungerBarSize + new Vector2(4, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { FontSize = 10, OutlineSize = 3, OutlineColor = Colors.Black },
        };
        _hungerBack.AddChild(_hungerText);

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

        _message = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0),
            LabelSettings = new LabelSettings { FontSize = 16, OutlineSize = 4, OutlineColor = Colors.Black },
        };
        _message.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _message.GrowHorizontal = Control.GrowDirection.Both;
        _message.GrowVertical = Control.GrowDirection.Begin;
        _message.OffsetBottom = -48;
        root.AddChild(_message);

        if (ShowControlsHint)
        {
            var hint = new Label
            {
                Text = "WASD / left-click move, attack, use   Shift+click attack in place   Space attack   E interact   I inventory   C crafting   H rest at camp   J journal   T track quest   O sound   F5 save   F9 load",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Modulate = new Color(1, 1, 1, 0.6f),
                LabelSettings = new LabelSettings { FontSize = 11, OutlineSize = 3, OutlineColor = Colors.Black },
            };
            hint.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
            hint.GrowVertical = Control.GrowDirection.Begin;
            hint.OffsetLeft = 16;
            hint.OffsetBottom = -12;
            root.AddChild(hint);
        }

        // Inventory window, centred; hidden until I is pressed.
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(center);
        center.AddChild(new InventoryPanel { Player = Player ?? GetTree().GetFirstNodeInGroup("player") as Player });

        // Objective marker's compass (edge-of-screen arrow), drawn under the windows.
        var objective = new ObjectiveHud();
        root.AddChild(objective);

        // Top-right column: the tracked objective's line, then the quest toasts.
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Begin };
        column.AddThemeConstantOverride("separation", 4);
        column.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        column.GrowHorizontal = Control.GrowDirection.Begin;
        column.OffsetRight = -16;
        column.OffsetTop = 16;
        root.AddChild(column);
        column.AddChild(objective.LineLabel);
        _toasts = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Begin };
        _toasts.AddThemeConstantOverride("separation", 2);
        column.AddChild(_toasts);

        // Quest journal, docked right (can be open next to the inventory); hidden until J is pressed.
        var journal = new JournalPanel();
        journal.SetAnchorsPreset(Control.LayoutPreset.CenterRight);
        journal.GrowHorizontal = Control.GrowDirection.Begin;
        journal.GrowVertical = Control.GrowDirection.Both;
        journal.OffsetRight = -16;
        root.AddChild(journal);

        // Crafting window (C), docked left; hidden until opened. Recipes come from resources/crafting/recipe_library.tres.
        var crafting = new CraftingPanel { Player = Player ?? GetTree().GetFirstNodeInGroup("player") as Player };
        crafting.SetAnchorsPreset(Control.LayoutPreset.CenterLeft);
        crafting.GrowVertical = Control.GrowDirection.Both;
        crafting.OffsetLeft = 16;
        root.AddChild(crafting);

        // Volume window (O), centred; hidden until opened. Settings live in user://settings.cfg, not in saves.
        var optionsCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        optionsCenter.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(optionsCenter);
        optionsCenter.AddChild(new AudioOptionsPanel());

        // Conversation box along the bottom; hidden unless a conversation is open (DialogueController).
        root.AddChild(new DialoguePanel());
    }
}
