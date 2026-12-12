using System;
using System.Collections.Generic;
using Game.Core.Audio;
using Game.Core.Shell;
using Game.Nodes.Audio;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>
/// The settings window, shared by the main menu and the pause menu (built in code like the other panels): a Sound tab
/// (Master, Music and Sound effects sliders, the old O window), a Display tab (window mode, vsync) and a Controls tab (rebind the gameplay
/// keys). Every change applies at once and is saved to <c>user://settings.cfg</c> (never to a save game): volumes by the
/// <c>AudioDirector</c>, display and keys by <see cref="GameSettings"/>. The owner shows and hides it and reacts to
/// <see cref="BackPressed"/>; while a key is being captured (<see cref="IsCapturing"/>) the screen takes every key press itself,
/// including Esc, so the owner must not treat Esc as "back" then.
/// </summary>
public partial class SettingsScreen : PanelContainer
{
    /// <summary>The Back button was pressed (the owner closes the screen).</summary>
    public event Action? BackPressed;

    private readonly (string Bus, string Label)[] _rows =
    {
        (AudioBuses.Master, "Master"), (AudioBuses.Music, "Music"), (AudioBuses.Sfx, "Sound effects"),
    };
    private readonly Dictionary<string, HSlider> _sliders = new();
    private readonly Dictionary<string, Label> _values = new();
    private readonly Dictionary<(string Action, int Slot), Button> _keyButtons = new();
    private OptionButton? _mode;
    private CheckBox? _vsync;
    private Label? _status;
    private bool _refreshing;
    private bool _audioDirty;       // a slider moved since the last save (hiding the screen then saves; a plain hide writes nothing)
    private (string Action, int Slot)? _capture;

    public bool IsCapturing => _capture != null;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        MouseFilter = MouseFilterEnum.Stop;
        Build();
        if (AudioDirector.Instance != null) AudioDirector.Instance.SettingsChanged += Refresh;
        if (GameSettings.Instance != null) GameSettings.Instance.Changed += Refresh;
        VisibilityChanged += OnVisibilityChanged;
        Refresh();
    }

    public override void _ExitTree()
    {
        if (AudioDirector.Instance != null) AudioDirector.Instance.SettingsChanged -= Refresh;
        if (GameSettings.Instance != null) GameSettings.Instance.Changed -= Refresh;
    }

    /// <summary>Stops waiting for a key (Esc in the owner, or the screen being hidden).</summary>
    public void CancelCapture()
    {
        if (_capture == null) return;
        _capture = null;
        SetStatus("");
        Refresh();
    }

    private void OnVisibilityChanged()
    {
        if (Visible) { Refresh(); return; }
        CancelCapture();
        if (!_audioDirty) return;
        _audioDirty = false;
        AudioDirector.Instance?.SaveSettings();
    }

    private void GoBack()
    {
        CancelCapture();
        BackPressed?.Invoke();
    }

    // --- building --------------------------------------------------------------------------------------------------

    private void Build()
    {
        AddThemeStyleboxOverride("panel", MenuUi.PanelStyle());
        VBoxContainer col = MenuUi.MakeColumn(10);
        AddChild(col);
        col.AddChild(MenuUi.MakeLabel("Settings", 22, MenuUi.Gold));

        var tabs = new TabContainer { CustomMinimumSize = new Vector2(520, 330) };
        col.AddChild(tabs);
        tabs.AddChild(BuildSound());
        tabs.AddChild(BuildDisplay());
        tabs.AddChild(BuildControls());

        _status = MenuUi.MakeLabel("", 12, MenuUi.Warn, wrap: true);
        // A fixed two-line height: a status message appearing or wrapping never changes the window's size.
        _status.CustomMinimumSize = new Vector2(520, 36);
        _status.ClipText = true;
        col.AddChild(_status);
        col.AddChild(MenuUi.MakeButton("Back", GoBack, 160f));
    }

    private Control BuildSound()
    {
        VBoxContainer col = MenuUi.MakeColumn(10);
        col.Name = "Sound";
        foreach ((string bus, string text) in _rows)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            row.AddChild(new Label { Text = text, CustomMinimumSize = new Vector2(120, 0) });
            var slider = new HSlider
            {
                MinValue = 0, MaxValue = 1, Step = 0.05, CustomMinimumSize = new Vector2(220, 20),
                SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None,
            };
            string id = bus;
            slider.ValueChanged += v =>
            {
                if (_refreshing) return;
                _audioDirty = true;
                AudioDirector.Instance?.SetVolume(id, (float)v);
            };
            slider.DragEnded += changed =>
            {
                if (!changed) return;
                _audioDirty = false;
                AudioDirector.Instance?.SaveSettings();
                if (id == AudioBuses.Sfx) AudioDirector.Play(CueIds.UiClick); // hear the new level
            };
            row.AddChild(slider);
            _sliders[bus] = slider;
            var value = new Label { CustomMinimumSize = new Vector2(48, 0), HorizontalAlignment = HorizontalAlignment.Right };
            row.AddChild(value);
            _values[bus] = value;
            col.AddChild(row);
        }
        col.AddChild(MenuUi.MakeLabel("Changes apply at once and are saved.", 11, MenuUi.Dim));
        return col;
    }

    private Control BuildDisplay()
    {
        VBoxContainer col = MenuUi.MakeColumn(12);
        col.Name = "Display";
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(new Label { Text = "Window mode", CustomMinimumSize = new Vector2(120, 0) });
        _mode = new OptionButton { CustomMinimumSize = new Vector2(220, 0), FocusMode = FocusModeEnum.None };
        foreach (WindowModeKind m in DisplaySettings.Modes) _mode.AddItem(DisplaySettings.Label(m), (int)m);
        _mode.ItemSelected += OnModeSelected;
        row.AddChild(_mode);
        col.AddChild(row);
        _vsync = new CheckBox { Text = "Vertical sync", FocusMode = FocusModeEnum.None };
        _vsync.Toggled += OnVsyncToggled;
        col.AddChild(_vsync);
        col.AddChild(MenuUi.MakeLabel("Changes apply at once and are saved.", 11, MenuUi.Dim));
        return col;
    }

    private Control BuildControls()
    {
        VBoxContainer col = MenuUi.MakeColumn(8);
        col.Name = "Controls";
        col.AddChild(MenuUi.MakeLabel("Click a key, then press the new one. Esc cancels; Delete clears the second key.", 11, MenuUi.Dim, wrap: true));
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(500, 230),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        col.AddChild(scroll);
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 4);
        scroll.AddChild(grid);
        foreach (BindableAction a in KeyBindings.Actions)
        {
            grid.AddChild(new Label { Text = a.Label, CustomMinimumSize = new Vector2(170, 0) });
            for (int slot = 0; slot < KeyBindings.Slots; slot++)
            {
                string action = a.Id;
                int s = slot;
                var b = new Button { CustomMinimumSize = new Vector2(120, 28), FocusMode = FocusModeEnum.None, ClipText = true };
                b.Pressed += () => StartCapture(action, s);
                grid.AddChild(b);
                _keyButtons[(a.Id, slot)] = b;
            }
        }
        col.AddChild(MenuUi.MakeButton("Reset keys to defaults", () =>
        {
            CancelCapture();
            GameSettings.Instance?.ResetBindings();
            SetStatus("Keys reset to defaults.", false);
        }, 200f));
        return col;
    }

    // --- changes ---------------------------------------------------------------------------------------------------

    private void OnModeSelected(long index)
    {
        if (_refreshing || GameSettings.Instance is not { } g) return;
        g.SetDisplay(g.Display with { Mode = DisplaySettings.Modes[(int)index] });
    }

    private void OnVsyncToggled(bool on)
    {
        if (_refreshing || GameSettings.Instance is not { } g) return;
        g.SetDisplay(g.Display with { VSync = on });
    }

    private void StartCapture(string action, int slot)
    {
        _capture = (action, slot);
        string label = KeyBindings.Find(action)?.Label ?? action;
        SetStatus($"Press a key for \"{label}\" ({(slot == 0 ? "main" : "second")} key). Esc cancels.", false);
        Refresh();
    }

    public override void _Input(InputEvent @event)
    {
        if (_capture is not { } cap || !Visible) return;
        if (@event is not InputEventKey { Pressed: true, Echo: false } key) return;
        GetViewport().SetInputAsHandled();
        int code = (int)(key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode);
        GameSettings? g = GameSettings.Instance;
        if (g == null) { CancelCapture(); return; }
        if (code == KeyBindings.KeyEscape) { CancelCapture(); return; }
        if (code is KeyBindings.KeyDelete or KeyBindings.KeyBackspace)
        {
            if (cap.Slot == 0) { SetStatus("The main key can't be cleared; press another key, or Esc to cancel.", true); return; }
            g.ClearBinding(cap.Action, cap.Slot);
            _capture = null;
            SetStatus("Cleared.", false);
            Refresh();
            return;
        }
        BindResult r = g.Rebind(cap.Action, cap.Slot, code);
        string key_ = KeyLabels.OfKey(code);
        switch (r.Status)
        {
            case BindStatus.Reserved:
                SetStatus($"{key_} is kept by the game (Esc pauses, Enter confirms, N is the debug overlay). Press another key.", true);
                return;
            case BindStatus.WouldLeaveUnbound:
                SetStatus($"{key_} is the main key of \"{KeyBindings.Find(r.Other!)?.Label}\"; give that action another key first.", true);
                return;
            case BindStatus.Invalid:
                SetStatus("That key can't be used.", true);
                return;
            case BindStatus.Swapped:
                SetStatus($"{key_} moved here from \"{KeyBindings.Find(r.Other!)?.Label}\", which took the old key.", false);
                break;
            default:
                SetStatus("", false);
                break;
        }
        _capture = null;
        Refresh();
    }

    // --- showing ---------------------------------------------------------------------------------------------------

    private void SetStatus(string text, bool warn = false)
    {
        if (_status == null) return;
        _status.Text = text;
        _status.LabelSettings!.FontColor = warn ? MenuUi.Warn : MenuUi.Dim;
    }

    private void Refresh()
    {
        _refreshing = true;
        AudioDirector? d = AudioDirector.Instance;
        foreach ((string bus, _) in _rows)
        {
            float v = d?.GetVolume(bus) ?? 1f;
            if (_sliders.TryGetValue(bus, out HSlider? s)) s.Value = v;
            if (_values.TryGetValue(bus, out Label? l)) l.Text = $"{Mathf.RoundToInt(v * 100f)}%";
        }
        DisplaySettings display = GameSettings.Instance?.Display ?? DisplaySettings.Default;
        if (_mode != null) _mode.Selected = Array.IndexOf(DisplaySettings.Modes, display.Mode);
        if (_vsync != null) _vsync.ButtonPressed = display.VSync;
        KeyBindings keys = GameSettings.Instance?.Bindings ?? KeyBindings.Defaults();
        foreach (((string action, int slot), Button b) in _keyButtons)
        {
            bool capturing = _capture is { } c && c.Action == action && c.Slot == slot;
            b.Text = capturing ? "press a key..." : KeyLabels.OfKey(keys.Get(action, slot));
        }
        _refreshing = false;
    }
}
