using Game.Core.Audio;
using Game.Nodes.Audio;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// A small volume window (O): Master, Music and SFX sliders. Changes apply at once and are written to
/// user://settings.cfg when a slider is released or the window closes. Esc or O closes it. Built in code like the
/// other panels; hidden until opened. Does nothing if there is no <see cref="AudioDirector"/>.
/// </summary>
public partial class AudioOptionsPanel : PanelContainer
{
    private static readonly Color Gold = new(1f, 0.85f, 0.55f);
    private static readonly Color Dim = new(0.75f, 0.72f, 0.66f);

    private readonly (string Bus, string Label)[] _rows =
    {
        (AudioBuses.Master, "Master"), (AudioBuses.Music, "Music"), (AudioBuses.Sfx, "Sound effects"),
    };
    private readonly System.Collections.Generic.Dictionary<string, HSlider> _sliders = new();
    private readonly System.Collections.Generic.Dictionary<string, Label> _values = new();
    private bool _refreshing;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        Build();
        if (AudioDirector.Instance != null) AudioDirector.Instance.SettingsChanged += Refresh;
        Refresh();
    }

    public override void _ExitTree()
    {
        if (AudioDirector.Instance != null) AudioDirector.Instance.SettingsChanged -= Refresh;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        bool toggle = @event.IsActionPressed(InputSetup.Options);
        if (!toggle && !(Visible && @event.IsActionPressed("ui_cancel"))) return;
        GetViewport().SetInputAsHandled();
        SetOpen(toggle && !Visible);
    }

    private void SetOpen(bool open)
    {
        if (open == Visible) return;
        Visible = open;
        AudioDirector.Play(CueIds.UiClick);
        if (open) Refresh();
        else AudioDirector.Instance?.SaveSettings();
    }

    private void Build()
    {
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.045f, 0.04f, 0.94f),
            BorderColor = new Color(0.45f, 0.36f, 0.25f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12,
        });
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        AddChild(col);
        col.AddChild(MakeLabel("Sound", 18, Gold));

        foreach ((string bus, string text) in _rows)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            row.AddChild(new Label { Text = text, CustomMinimumSize = new Vector2(110, 0) });

            var slider = new HSlider
            {
                MinValue = 0, MaxValue = 1, Step = 0.05, CustomMinimumSize = new Vector2(180, 20),
                SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None,
            };
            string id = bus;
            slider.ValueChanged += v =>
            {
                if (!_refreshing) AudioDirector.Instance?.SetVolume(id, (float)v);
            };
            slider.DragEnded += changed =>
            {
                if (!changed) return;
                AudioDirector.Instance?.SaveSettings();
                if (id == AudioBuses.Sfx) AudioDirector.Play(CueIds.UiClick); // hear the new level
            };
            row.AddChild(slider);
            _sliders[bus] = slider;

            var value = new Label { CustomMinimumSize = new Vector2(44, 0), HorizontalAlignment = HorizontalAlignment.Right };
            row.AddChild(value);
            _values[bus] = value;
            col.AddChild(row);
        }
        col.AddChild(MakeLabel("O or Esc: close", 11, Dim));
    }

    private void Refresh()
    {
        AudioDirector? d = AudioDirector.Instance;
        _refreshing = true;
        foreach ((string bus, _) in _rows)
        {
            float v = d?.GetVolume(bus) ?? 1f;
            if (_sliders.TryGetValue(bus, out HSlider? s)) s.Value = v;
            if (_values.TryGetValue(bus, out Label? l)) l.Text = $"{Mathf.RoundToInt(v * 100f)}%";
        }
        _refreshing = false;
    }

    private static Label MakeLabel(string text, int size, Color color) => new()
    {
        Text = text,
        MouseFilter = MouseFilterEnum.Ignore,
        LabelSettings = new LabelSettings { FontSize = size, FontColor = color, OutlineSize = 2, OutlineColor = Colors.Black },
    };
}
