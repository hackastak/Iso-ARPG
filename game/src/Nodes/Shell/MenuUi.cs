using System;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>Small helpers so the main menu, the pause menu, the settings and the credits look alike (built in code, no theme, like the HUD panels).</summary>
internal static class MenuUi
{
    public static readonly Color Gold = new(1f, 0.85f, 0.55f);
    public static readonly Color Dim = new(0.75f, 0.72f, 0.66f);
    public static readonly Color Warn = new(1f, 0.6f, 0.45f);

    public static StyleBoxFlat PanelStyle() => new()
    {
        BgColor = new Color(0.05f, 0.045f, 0.04f, 0.96f),
        BorderColor = new Color(0.45f, 0.36f, 0.25f),
        BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
        ContentMarginLeft = 20, ContentMarginRight = 20, ContentMarginTop = 16, ContentMarginBottom = 16,
    };

    public static Label MakeLabel(string text, int size, Color color, bool wrap = false) => new()
    {
        Text = text,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
        LabelSettings = new LabelSettings { FontSize = size, FontColor = color, OutlineSize = 2, OutlineColor = Colors.Black },
    };

    public static Button MakeButton(string text, Action onPressed, float minWidth = 240f)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(minWidth, 34), MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        b.Pressed += onPressed;
        return b;
    }

    public static VBoxContainer MakeColumn(int separation = 8)
    {
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", separation);
        return col;
    }
}
