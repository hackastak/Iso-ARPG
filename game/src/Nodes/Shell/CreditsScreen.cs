using System;
using Game.Data;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>
/// The credits window (main menu): built in code from the <see cref="CreditsData"/> resource (resources/credits/credits.tres), so the
/// text and links live in data. A line with a link is a clickable link that opens the page in the browser. A test keeps the data in
/// step with CREDITS.md.
/// </summary>
public partial class CreditsScreen : PanelContainer
{
    public event Action? BackPressed;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", MenuUi.PanelStyle());
        CreditsData? data = ResourceLoader.Exists(CreditsData.DefaultPath) ? GD.Load<CreditsData>(CreditsData.DefaultPath) : null;
        VBoxContainer col = MenuUi.MakeColumn(10);
        AddChild(col);
        col.AddChild(MenuUi.MakeLabel(data?.Title is { Length: > 0 } t ? t : "Credits", 22, MenuUi.Gold));

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(560, 340),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        col.AddChild(scroll);
        VBoxContainer list = MenuUi.MakeColumn(4);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);

        if (data == null)
        {
            list.AddChild(MenuUi.MakeLabel($"The credits file is missing ({CreditsData.DefaultPath}).", 14, MenuUi.Warn, wrap: true));
        }
        else
        {
            foreach (CreditSectionData? section in data.Sections)
            {
                if (section == null) continue;
                var heading = MenuUi.MakeLabel(section.Heading, 16, MenuUi.Gold);
                heading.CustomMinimumSize = new Vector2(0, 28);
                list.AddChild(heading);
                foreach (CreditLineData? line in section.Lines)
                {
                    if (line == null) continue;
                    if (line.Url.Length > 0)
                        list.AddChild(new LinkButton { Text = line.Text, Uri = line.Url, TooltipText = line.Url, SizeFlagsHorizontal = SizeFlags.ShrinkBegin, MouseDefaultCursorShape = CursorShape.PointingHand });
                    else
                        list.AddChild(MenuUi.MakeLabel(line.Text, 14, Colors.White));
                    if (line.Note.Length > 0) list.AddChild(MenuUi.MakeLabel(line.Note, 11, MenuUi.Dim, wrap: true));
                }
                list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
            }
            if (data.Footer.Length > 0) list.AddChild(MenuUi.MakeLabel(data.Footer, 11, MenuUi.Dim, wrap: true));
        }
        col.AddChild(MenuUi.MakeButton("Back", () => BackPressed?.Invoke(), 160f));
    }
}
