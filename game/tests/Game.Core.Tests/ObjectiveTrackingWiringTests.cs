using System.Text.RegularExpressions;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The objective tracking pieces that live in project settings and the level scene.</summary>
public class ObjectiveTrackingWiringTests
{
    [Fact]
    public void TrackQuestAction_IsBoundToT_AndTheLevelHasTheGuide()
    {
        Assert.Matches(new Regex("\\ntrack_quest=\\{[^}]*\"physical_keycode\":84"), RepoFiles.Read("project.godot"));
        Assert.Contains("AddKey(TrackQuest, Key.T)", RepoFiles.Read("src/Nodes/InputSetup.cs"));
        string level = RepoFiles.Read("scenes/levels/TestLevel.tscn");
        Assert.Contains("res://src/Nodes/Quests/ObjectiveGuide.cs", level);
        Assert.Contains("[node name=\"ObjectiveGuide\"", level);
    }
}
