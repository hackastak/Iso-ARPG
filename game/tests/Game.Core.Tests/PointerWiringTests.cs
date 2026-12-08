using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The mouse control pieces that live in project settings and scenes (GD-19).</summary>
public class PointerWiringTests
{
    private static string Block(string project, string action)
    {
        Match m = Regex.Match(project, "\\n" + action + "=\\{(.*?)\\n\\}", RegexOptions.Singleline);
        Assert.True(m.Success, action);
        return m.Groups[1].Value;
    }

    [Fact]
    public void LeftMouseIsThePointerAction_AndAttackIsKeyboardOnly()
    {
        string project = RepoFiles.Read("project.godot");
        string pointer = Block(project, "pointer_primary");
        Assert.Contains("InputEventMouseButton", pointer);
        Assert.Contains("\"button_index\":1", pointer);
        string attack = Block(project, "attack");
        Assert.DoesNotContain("InputEventMouseButton", attack);
        Assert.Contains("\"physical_keycode\":32", attack); // Space
        string setup = RepoFiles.Read("src/Nodes/InputSetup.cs");
        Assert.Contains("Pointer = \"pointer_primary\"", setup);
        Assert.Contains("ActionEraseEvent(Attack", setup); // strips a stale mouse binding from older settings
    }

    [Fact]
    public void TheLevelHasTheClickController()
    {
        string level = RepoFiles.Read("scenes/levels/TestLevel.tscn");
        Assert.Contains("res://src/Nodes/Pointer/ClickController.cs", level);
        Assert.Contains("[node name=\"ClickController\"", level);
        Assert.True(File.Exists(RepoFiles.GamePath("src/Nodes/Pointer/ClickMarker.cs")));
    }

    [Fact]
    public void TheControlsHintMentionsTheMouse()
    {
        string hud = RepoFiles.Read("src/Nodes/UI/Hud.cs");
        Assert.Contains("left-click", hud);
        Assert.Contains("Shift+click", hud);
        Assert.DoesNotContain("LMB/Space", hud);
    }
}
