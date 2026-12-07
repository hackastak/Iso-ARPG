using Game.Core.Quests;
using Game.Nodes.Quests;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// The objective's HUD parts, fed by the <see cref="ObjectiveGuide"/>: a one-line tracker (<see cref="LineLabel"/>, which the
/// HUD puts above the toasts) and an edge-of-screen compass arrow, with the distance in tiles, drawn when the marker is
/// off screen. Both hide when the guide is inactive (nothing tracked, a conversation, a door or boat fade, dead).
/// </summary>
public partial class ObjectiveHud : Control
{
    private const float Margin = 52f;
    private static readonly Color Gold = new(1f, 0.85f, 0.3f);
    private static readonly Color Blue = new(0.55f, 0.85f, 1f);

    /// <summary>When true, the line also hides if the objective has nothing to point at. Off: the line stays (useful for "collect 3 flint").</summary>
    [Export] public bool HideLineWithoutTarget { get; set; }

    public Label LineLabel { get; }

    private ObjectiveGuide? _guide;
    private CompassPoint _compass;
    private bool _showCompass;
    private string _text = "";
    private Color _color = Gold;

    public ObjectiveHud()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        LineLabel = new Label
        {
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(360, 0),
            MouseFilter = MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { FontSize = 13, FontColor = new Color(0.95f, 0.93f, 0.85f), OutlineSize = 4, OutlineColor = Colors.Black },
        };
    }

    public override void _Process(double delta)
    {
        _guide ??= GetTree().GetFirstNodeInGroup(ObjectiveGuide.Group) as ObjectiveGuide;
        bool wasCompass = _showCompass;
        _showCompass = false;
        if (_guide is not { Active: true })
        {
            LineLabel.Visible = false;
            if (wasCompass) QueueRedraw();
            return;
        }
        LineLabel.Text = "◆ " + _guide.Line;
        LineLabel.Visible = !(HideLineWithoutTarget && _guide.Current == null);

        if (_guide.Current is { } g)
        {
            Vector2 screen = GetViewport().GetCanvasTransform() * _guide.MarkerGlobal;
            Vector2 size = GetViewportRect().Size;
            _compass = CompassMath.Clamp(new System.Numerics.Vector2(screen.X, screen.Y), new System.Numerics.Vector2(size.X, size.Y), Margin);
            _showCompass = _compass.OffScreen;
            _color = g.Kind == GuideKind.Exit ? Blue : Gold;
            int tiles = Mathf.Max(1, Mathf.RoundToInt(_guide.Tiles));
            _text = $"{tiles} {(tiles == 1 ? "tile" : "tiles")}" + (_guide.Hint.Length > 0 ? $"  {_guide.Hint}" : "");
        }
        if (_showCompass || wasCompass) QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_showCompass) return;
        var pos = new Vector2(_compass.Position.X, _compass.Position.Y);
        DrawSetTransform(pos, _compass.Angle, Vector2.One);
        var head = new[] { new Vector2(15, 0), new Vector2(-9, -11), new Vector2(-3, 0), new Vector2(-9, 11) };
        DrawColoredPolygon(head, _color);
        DrawPolyline(new[] { head[0], head[1], head[2], head[3], head[0] }, new Color(0.1f, 0.07f, 0.03f), 2f);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

        Font font = ThemeDB.FallbackFont;
        const int size = 13;
        Vector2 extent = font.GetStringSize(_text, HorizontalAlignment.Left, -1, size);
        Vector2 dir = new(Mathf.Cos(_compass.Angle), Mathf.Sin(_compass.Angle));
        // The label sits just inside the arrow: centred, pushed back along the arrow's direction by its own half size.
        Vector2 centre = pos - new Vector2(dir.X * (extent.X * 0.5f + 20f), dir.Y * (extent.Y * 0.5f + 18f));
        Vector2 at = centre - new Vector2(extent.X * 0.5f, -extent.Y * 0.3f);
        Vector2 vp = GetViewportRect().Size;
        at = new Vector2(Mathf.Clamp(at.X, 4f, vp.X - extent.X - 4f), Mathf.Clamp(at.Y, extent.Y, vp.Y - 4f));
        DrawStringOutline(font, at, _text, HorizontalAlignment.Left, -1, size, 4, Colors.Black);
        DrawString(font, at, _text, HorizontalAlignment.Left, -1, size, _color);
    }
}
