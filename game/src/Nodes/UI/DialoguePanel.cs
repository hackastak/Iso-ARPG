using System.Collections.Generic;
using Game.Core.Audio;
using Game.Core.Dialogue;
using Game.Core.Interaction;
using Game.Nodes.Audio;
using Game.Nodes.Dialogues;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// The conversation box along the bottom of the screen (built in code like the journal): speaker name, the line, and the
/// visible choices. Hidden unless the <see cref="DialogueController"/> has a conversation open. Controls while open:
/// E / Enter / click advance a plain line or pick the highlighted choice; 1-9 pick a choice; Up/Down (or W/S) move the
/// highlight; the mouse highlights and clicks; Esc closes. It handles input before the rest of the game (so E doesn't also
/// pick things up and I/J don't open panels), and the controller locks the player's movement and attacks meanwhile and pauses the world, so this box runs in the "always" process mode.
/// </summary>
public partial class DialoguePanel : PanelContainer
{
    private static readonly Color Gold = new(1f, 0.85f, 0.55f);
    private static readonly Color Dim = new(0.75f, 0.72f, 0.66f);
    private static readonly Color Pick = new(1f, 0.92f, 0.6f);

    public DialogueController? Controller { get; set; }

    private Label? _speaker;
    private Label? _line;
    private VBoxContainer? _choices;
    private Label? _hint;
    private readonly List<Button> _buttons = new();
    private int _selected;
    private bool _wasOpen;

    public override void _Ready()
    {
        // The world is paused while a conversation is open (DialogueController); the box must keep taking input and clicks.
        ProcessMode = ProcessModeEnum.Always;
        InputSetup.EnsureDefaults();
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        Controller ??= GetTree().GetFirstNodeInGroup(DialogueController.Group) as DialogueController;
        Build();
        if (Controller != null) Controller.Updated += Refresh;
    }

    public override void _ExitTree()
    {
        if (Controller != null) Controller.Updated -= Refresh;
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || Controller is not { IsOpen: true } c) return;
        if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            int n = NumberKey(key.Keycode);
            if (@event.IsActionPressed("ui_cancel")) c.Close();
            else if (n > 0) { if (n <= _buttons.Count) c.Choose(n - 1); }
            else if (@event.IsActionPressed(InputSetup.Interact) || @event.IsActionPressed("ui_accept")) Confirm();
            else if (@event.IsActionPressed("ui_up") || @event.IsActionPressed("move_up")) Move(-1);
            else if (@event.IsActionPressed("ui_down") || @event.IsActionPressed("move_down")) Move(1);
            else if (!IsBlockedAction(@event)) return; // F5, F9, ... pass; the windows and the camp key are swallowed
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>The windows (I, J, C), the settings key (O) and the camp key (H) do nothing behind the dialogue box: see <see cref="ConversationInput"/>.</summary>
    private static bool IsBlockedAction(InputEvent @event)
    {
        foreach (string action in ConversationInput.BlockedActions)
            if (InputMap.HasAction(action) && @event.IsActionPressed(action)) return true;
        return false;
    }

    public override void _GuiInput(InputEvent @event)
    {
        // A click on the line (not on a choice button, which handles its own) advances a plain line.
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && _buttons.Count == 0 && Controller is { IsOpen: true })
        {
            AcceptEvent();
            Controller.Advance();
        }
    }

    private static int NumberKey(Key k) => k switch
    {
        >= Key.Key1 and <= Key.Key9 => (int)(k - Key.Key1) + 1,
        >= Key.Kp1 and <= Key.Kp9 => (int)(k - Key.Kp1) + 1,
        _ => 0,
    };

    private void Confirm()
    {
        if (Controller == null) return;
        if (_buttons.Count > 0) Controller.Choose(Mathf.Clamp(_selected, 0, _buttons.Count - 1));
        else Controller.Advance();
    }

    private void Move(int step)
    {
        if (_buttons.Count == 0) return;
        _selected = (_selected + step + _buttons.Count) % _buttons.Count;
        UpdateSelection();
    }

    private void Build()
    {
        SetAnchorsPreset(LayoutPreset.BottomWide);
        GrowVertical = GrowDirection.Begin;
        OffsetLeft = 96;
        OffsetRight = -96;
        OffsetBottom = -56;
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.045f, 0.04f, 0.94f),
            BorderColor = new Color(0.45f, 0.36f, 0.25f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 10, ContentMarginBottom = 8,
        });
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        AddChild(col);
        _speaker = MakeLabel(17, Gold);
        col.AddChild(_speaker);
        _line = MakeLabel(15, Colors.White);
        _line.CustomMinimumSize = new Vector2(0, 46);
        col.AddChild(_line);
        _choices = new VBoxContainer();
        _choices.AddThemeConstantOverride("separation", 2);
        col.AddChild(_choices);
        _hint = MakeLabel(10, Dim);
        col.AddChild(_hint);
    }

    private void Refresh()
    {
        bool open = Controller is { IsOpen: true };
        Visible = open;
        if (open && _wasOpen) AudioDirector.Play(CueIds.DialogueAdvance); // the opening cue is played on the TalkedTo event
        _wasOpen = open;
        if (!open || _speaker == null || _line == null || _choices == null || _hint == null) return;
        _speaker.Text = Controller!.SpeakerName;
        _speaker.Visible = _speaker.Text.Length > 0;
        _line.Text = Controller.Session!.Text;

        _buttons.Clear();
        foreach (Node n in _choices.GetChildren())
        {
            _choices.RemoveChild(n);
            n.QueueFree();
        }
        IReadOnlyList<VisibleChoice> list = Controller.Session.Choices;
        for (int i = 0; i < list.Count; i++)
        {
            int index = i;
            var b = new Button
            {
                Text = $"{i + 1}. {list[i].Text}",
                Flat = true,
                Alignment = HorizontalAlignment.Left,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            b.AddThemeFontSizeOverride("font_size", 14);
            b.MouseEntered += () => { _selected = index; UpdateSelection(); };
            b.Pressed += () => Controller?.Choose(index);
            _choices.AddChild(b);
            _buttons.Add(b);
        }
        _selected = 0;
        UpdateSelection();
        _hint.Text = list.Count > 0
            ? "1-9 / click: choose    Up/Down + E: choose    Esc: close"
            : "E / click: continue    Esc: close";
    }

    private void UpdateSelection()
    {
        for (int i = 0; i < _buttons.Count; i++)
        {
            Color c = i == _selected ? Pick : new Color(0.85f, 0.83f, 0.78f);
            foreach (string name in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
                _buttons[i].AddThemeColorOverride(name, c);
            string text = _buttons[i].Text;
            _buttons[i].Text = (i == _selected ? "> " : "  ") + text.TrimStart('>', ' ');
        }
    }

    private static Label MakeLabel(int size, Color color) => new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        MouseFilter = MouseFilterEnum.Ignore,
        LabelSettings = new LabelSettings { FontSize = size, FontColor = color, OutlineSize = 2, OutlineColor = Colors.Black },
    };
}
