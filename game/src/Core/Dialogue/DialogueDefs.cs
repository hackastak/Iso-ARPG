using System;
using System.Collections.Generic;

namespace Game.Core.Dialogue;

/// <summary>What a dialogue node or choice may require. Quest states come from the <c>QuestLog</c>; items from the bag.</summary>
public enum ConditionKind
{
    QuestNotStarted = 0,
    QuestActive = 1,
    QuestComplete = 2,
    /// <summary>The bag holds at least <see cref="ConditionDef.Count"/> of the item.</summary>
    HasItem = 3,
    FlagSet = 4,
    FlagNotSet = 5,
}

/// <summary>What a node (when it is shown) or a choice (when it is picked) may do.</summary>
public enum ActionKind
{
    StartQuest = 0,
    GiveItem = 1,
    TakeItem = 2,
    SetFlag = 3,
    ClearFlag = 4,
}

/// <summary><see cref="Target"/> is a quest id, an item id or a flag name depending on the kind; <see cref="Count"/> only matters for items.</summary>
public sealed record ConditionDef(ConditionKind Kind, string Target, int Count = 1);

public sealed record ActionDef(ActionKind Kind, string Target, int Count = 1);

/// <summary>
/// A way out of a node. <see cref="Text"/> is what the player picks; an empty text makes it a "continue" link (the line is
/// advanced with E/click and the first visible continue link is taken). <see cref="Next"/> is a node id; empty ends the
/// conversation. A choice is visible when its <see cref="Conditions"/> pass and (if it has a Next) the target node's own
/// conditions pass.
/// </summary>
public sealed record ChoiceDef(string Text = "", string Next = "")
{
    public IReadOnlyList<ConditionDef> Conditions { get; init; } = Array.Empty<ConditionDef>();
    /// <summary>Run when the choice is picked, before moving on.</summary>
    public IReadOnlyList<ActionDef> Actions { get; init; } = Array.Empty<ActionDef>();
}

/// <summary>
/// One line of a conversation. <see cref="Entry"/> nodes are where a conversation can begin: the first entry node (in list
/// order) whose conditions pass is used. <see cref="Actions"/> run when the node is shown. A node's choices are either all
/// text choices or all continue links (<see cref="ChoiceDef.Text"/> empty); no choices ends the conversation after the line.
/// An empty <see cref="Speaker"/> means the NPC's own name.
/// </summary>
public sealed record DialogueNodeDef(string Id, string Speaker = "", string Text = "", bool Entry = false)
{
    public IReadOnlyList<ConditionDef> Conditions { get; init; } = Array.Empty<ConditionDef>();
    public IReadOnlyList<ActionDef> Actions { get; init; } = Array.Empty<ActionDef>();
    public IReadOnlyList<ChoiceDef> Choices { get; init; } = Array.Empty<ChoiceDef>();
}

public sealed record DialogueDef(string Id, IReadOnlyList<DialogueNodeDef> Nodes)
{
    public DialogueNodeDef? Find(string id)
    {
        foreach (DialogueNodeDef n in Nodes)
            if (n.Id == id) return n;
        return null;
    }
}
