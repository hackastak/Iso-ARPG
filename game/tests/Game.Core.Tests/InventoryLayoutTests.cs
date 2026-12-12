using System.Text.RegularExpressions;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The bag window keeps a fixed size: its details sit in a fixed-height scroll area and nothing in it can grow the window (read as text from the C# sources, no Godot).</summary>
public class InventoryLayoutTests
{
    private static string Src(string rel) => RepoFiles.Read(rel);

    [Fact]
    public void TheBagWindow_HasAFixedSize()
    {
        string panel = Src("src/Nodes/UI/InventoryPanel.cs");
        Assert.Matches(@"public static readonly Vector2 WindowSize = new\(\d+, \d+\);", panel);
        Assert.Contains("CustomMinimumSize = WindowSize;", panel);
    }

    [Fact]
    public void TheItemDetails_AreInAFixedHeightScrollArea()
    {
        string panel = Src("src/Nodes/UI/InventoryPanel.cs");
        Assert.Matches(@"public static readonly Vector2 DetailsSize = new\(\d+, \d+\);", panel);
        int scroll = panel.IndexOf("_detailsScroll = new ScrollContainer", System.StringComparison.Ordinal);
        Assert.True(scroll > 0, "the details need a ScrollContainer");
        string block = panel[scroll..panel.IndexOf("};", scroll, System.StringComparison.Ordinal)];
        Assert.Contains("CustomMinimumSize = new Vector2(DetailsSize.X, DetailsSize.Y - 20)", block);
        Assert.Contains("HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled", block);
        Assert.Contains("_detailsScroll.AddChild(_details);", panel);
        // the old fixed-minimum details label grew with its text
        Assert.DoesNotContain("_details.CustomMinimumSize", panel);
    }

    [Fact]
    public void TheNameAndStats_AreClipped_SoTheyCannotWidenTheWindow()
    {
        string panel = Src("src/Nodes/UI/InventoryPanel.cs");
        Assert.Contains("_detailsName.ClipText = true;", panel);
        Assert.Contains("_detailsName.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;", panel);
        Assert.Contains("_stats.ClipText = true;", panel);
    }

    [Fact]
    public void TheDetails_KeepTheLastItem_WhenNothingIsHoveredOrSelected()
    {
        string panel = Src("src/Nodes/UI/InventoryPanel.cs");
        Assert.Contains("else if (_lastId != null)", panel);
        Assert.Contains("_lastId = null;", panel); // forgotten when the window is opened or closed
    }

    [Fact]
    public void TheSlots_AreFixedSquares_DrawnInsideThemselves()
    {
        string slot = Src("src/Nodes/UI/ItemSlotView.cs");
        Assert.Contains("CustomMinimumSize = new Vector2(44, 44);", slot);
        Assert.DoesNotContain("AddChild", slot); // drawn in _Draw: names and stack counts can't change its size
    }

    [Fact]
    public void TheCraftingList_Scrolls_InsideAFixedArea()
    {
        string panel = Src("src/Nodes/UI/CraftingPanel.cs");
        Assert.Contains("CustomMinimumSize = new Vector2(Width, 340)", panel);
        Assert.Contains("HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled", panel);
    }

    [Fact]
    public void TheSettingsScreen_HasAFixedTabArea_AndAFixedHeightStatusLine()
    {
        string screen = Src("src/Nodes/Shell/SettingsScreen.cs");
        Assert.Contains("CustomMinimumSize = new Vector2(520, 330)", screen);
        Assert.Contains("_status.CustomMinimumSize = new Vector2(520, 36);", screen);
        Assert.Contains("_status.ClipText = true;", screen);
    }
}
