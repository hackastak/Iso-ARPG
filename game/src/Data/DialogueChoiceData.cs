using System.Linq;
using Game.Core.Dialogue;
using Godot;

namespace Game.Data;

/// <summary>A way out of a <see cref="DialogueNodeData"/> (a sub-resource). See docs/dialogue.md.</summary>
[GlobalClass]
public partial class DialogueChoiceData : Resource
{
    /// <summary>What the player picks. Empty = a "continue" link: the line is advanced with E/click.</summary>
    [Export] public string Text { get; set; } = "";
    /// <summary>Id of the node this leads to; empty ends the conversation.</summary>
    [Export] public string Next { get; set; } = "";
    [Export] public Godot.Collections.Array<DialogueConditionData> Conditions { get; set; } = new();
    /// <summary>Run when the choice is picked, before moving on.</summary>
    [Export] public Godot.Collections.Array<DialogueActionData> Actions { get; set; } = new();

    public ChoiceDef ToCore() => new(Text, Next.Trim())
    {
        Conditions = Conditions.Where(c => c != null).Select(c => c.ToCore()).ToList(),
        Actions = Actions.Where(a => a != null).Select(a => a.ToCore()).ToList(),
    };
}
