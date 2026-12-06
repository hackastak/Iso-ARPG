using System.Linq;
using Game.Core.Dialogue;
using Godot;

namespace Game.Data;

/// <summary>
/// A conversation as a graph of <see cref="DialogueNodeData"/>: speaker, line and choices to the next node or the end,
/// with conditions (quest state, items, flags) and actions (start a quest, give/take items, set a flag). Setting-agnostic.
/// An <see cref="NpcData"/> points at one. See docs/dialogue.md.
/// </summary>
[GlobalClass]
public partial class DialogueData : Resource
{
    /// <summary>Stable id (the NPC refers to it).</summary>
    [Export] public string Id { get; set; } = "";
    [Export] public Godot.Collections.Array<DialogueNodeData> Nodes { get; set; } = new();
    /// <summary>Placeholder/test content, not part of the game.</summary>
    [Export] public bool IsTestData { get; set; }

    public DialogueDef ToCore() => new(Id.Trim(), Nodes.Where(n => n != null).Select(n => n.ToCore()).ToList());
}
