using System.Linq;
using Game.Core.Audio;
using Game.Core.Quests;
using Game.Nodes.Audio;
using Game.Nodes.Quests;
using Godot;

namespace Game.Nodes.UI;

/// <summary>
/// Quest journal (toggle with J, close with Esc), built in code like the inventory: active quests with their
/// description, objective progress and rewards, then completed quests. Docked on the right so it can be open next to
/// the inventory. Refreshes when the <see cref="QuestTracker"/> changes.
/// </summary>
public partial class JournalPanel : PanelContainer
{
    private const float Width = 340f;
    private static readonly Color Gold = new(1f, 0.85f, 0.55f);
    private static readonly Color Dim = new(0.75f, 0.72f, 0.66f);

    public QuestTracker? Tracker { get; set; }

    private VBoxContainer? _list;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        Tracker ??= GetTree().GetFirstNodeInGroup(QuestTracker.Group) as QuestTracker;
        Build();
        if (Tracker != null) Tracker.Changed += Refresh;
        Refresh();
    }

    public override void _ExitTree()
    {
        if (Tracker != null) Tracker.Changed -= Refresh;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        bool toggle = @event.IsActionPressed(InputSetup.Journal);
        if (!toggle && !(Visible && @event.IsActionPressed("ui_cancel"))) return;
        GetViewport().SetInputAsHandled();
        bool wasOpen = Visible;
        Visible = toggle && !Visible;
        if (Visible != wasOpen) AudioDirector.Play(Visible ? CueIds.JournalOpen : CueIds.JournalClose);
        if (Visible) Refresh();
    }

    private void Build()
    {
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.045f, 0.04f, 0.92f),
            BorderColor = new Color(0.45f, 0.36f, 0.25f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10,
        });
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        AddChild(col);
        col.AddChild(MakeLabel("Journal", 18, Gold));
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(Width, 360),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        col.AddChild(scroll);
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_list);
        col.AddChild(MakeLabel("J / Esc to close   T cycles the tracked quest", 10, Dim));
    }

    private void Refresh()
    {
        if (_list == null) return;
        foreach (Node n in _list.GetChildren())
        {
            _list.RemoveChild(n);
            n.QueueFree();
        }
        QuestLog? log = Tracker?.Log;
        var active = log?.Active.ToList() ?? new();
        var done = log?.Completed.ToList() ?? new();
        if (active.Count == 0 && done.Count == 0)
        {
            _list.AddChild(MakeLabel("No quests yet.", 13, Dim));
            return;
        }

        _list.AddChild(MakeLabel("Active", 15, Gold));
        if (active.Count == 0) _list.AddChild(MakeLabel("  (none)", 12, Dim));
        foreach (QuestDef q in active)
        {
            bool tracked = Tracker?.Tracking.TrackedId == q.Id;
            _list.AddChild(TitleRow(q, tracked));
            if (!string.IsNullOrWhiteSpace(q.Description)) _list.AddChild(MakeLabel(q.Description.Trim(), 12, Dim));
            for (int i = 0; i < q.Objectives.Count; i++)
            {
                int p = log!.ProgressOf(q.Id, i);
                bool ok = p >= q.Objectives[i].Required;
                _list.AddChild(MakeLabel("  • " + QuestText.Line(q.Objectives[i], p), 12, ok ? new Color(0.6f, 0.9f, 0.6f) : Colors.White));
            }
            if (q.Rewards.Count > 0)
                _list.AddChild(MakeLabel("  Reward: " + string.Join(", ", q.Rewards.Select(r =>
                    r.Count > 1 ? $"{Tracker!.ItemName(r.ItemId)} x{r.Count}" : Tracker!.ItemName(r.ItemId))), 12, Dim));
        }

        _list.AddChild(MakeLabel("Completed", 15, Gold));
        if (done.Count == 0) _list.AddChild(MakeLabel("  (none)", 12, Dim));
        foreach (QuestDef q in done) _list.AddChild(MakeLabel("  ✓ " + TitleOf(q), 12, Dim));
    }

    /// <summary>The quest's title with a Track button (the tracked quest shows "Tracking" and is dimmed).</summary>
    private Control TitleRow(QuestDef q, bool tracked)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Label title = MakeLabel((tracked ? "◆ " : "") + TitleOf(q), 14, tracked ? Gold : Colors.White);
        title.CustomMinimumSize = new Vector2(Width - 110, 0);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(title);
        var button = new Button
        {
            Text = tracked ? "Tracking" : "Track",
            Disabled = tracked,
            FocusMode = FocusModeEnum.None, // Space is the attack key: a focused button would press on it
            CustomMinimumSize = new Vector2(76, 0),
            TooltipText = "Show this quest's objective on the map marker and compass (T cycles)",
        };
        string id = q.Id;
        button.Pressed += () => Tracker?.Track(id);
        row.AddChild(button);
        return row;
    }

    private static string TitleOf(QuestDef q) => q.IsTestData ? $"{q.Title} (test)" : q.Title;

    private static Label MakeLabel(string text, int size, Color color) => new()
    {
        Text = text,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(Width - 16, 0),
        MouseFilter = MouseFilterEnum.Ignore,
        LabelSettings = new LabelSettings { FontSize = size, FontColor = color, OutlineSize = 2, OutlineColor = Colors.Black },
    };
}
