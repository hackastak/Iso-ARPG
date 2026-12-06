using System.Linq;
using Game.Core.Dialogue;
using Godot;

namespace Game.Data;

/// <summary>One line of a <see cref="DialogueData"/> (a sub-resource). See docs/dialogue.md.</summary>
[GlobalClass]
public partial class DialogueNodeData : Resource
{
    /// <summary>Unique within the dialogue; choices point at it.</summary>
    [Export] public string Id { get; set; } = "";
    /// <summary>Shown above the line; empty = the NPC's name.</summary>
    [Export] public string Speaker { get; set; } = "";
    [Export(PropertyHint.MultilineText)] public string Text { get; set; } = "";
    /// <summary>A conversation can begin here: the first entry node (in list order) whose conditions pass is used.</summary>
    [Export] public bool Entry { get; set; }
    /// <summary>The node is only reachable (entry or via a choice) while these all pass.</summary>
    [Export] public Godot.Collections.Array<DialogueConditionData> Conditions { get; set; } = new();
    /// <summary>Run when the node is shown.</summary>
    [Export] public Godot.Collections.Array<DialogueActionData> Actions { get; set; } = new();
    [Export] public Godot.Collections.Array<DialogueChoiceData> Choices { get; set; } = new();

    public DialogueNodeDef ToCore() => new(Id.Trim(), Speaker, Text, Entry)
    {
        Conditions = Conditions.Where(c => c != null).Select(c => c.ToCore()).ToList(),
        Actions = Actions.Where(a => a != null).Select(a => a.ToCore()).ToList(),
        Choices = Choices.Where(c => c != null).Select(c => c.ToCore()).ToList(),
    };
}
