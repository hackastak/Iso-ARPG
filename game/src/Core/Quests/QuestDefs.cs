using System.Collections.Generic;

namespace Game.Core.Quests;

/// <summary>What an objective counts.</summary>
public enum ObjectiveKind
{
    /// <summary>Kill <see cref="ObjectiveDef.Count"/> enemies of type <see cref="ObjectiveDef.Target"/> (an EnemyData id).</summary>
    KillCount = 0,
    /// <summary>Enter area <see cref="ObjectiveDef.Target"/> (count is always 1).</summary>
    ReachArea = 1,
    /// <summary>Pick up <see cref="ObjectiveDef.Count"/> of item <see cref="ObjectiveDef.Target"/> (pickups after the quest starts).</summary>
    CollectItem = 2,
    /// <summary>Talk to NPC <see cref="ObjectiveDef.Target"/>. Counted when the player starts a conversation with that NPC (<see cref="Events.TalkedTo"/>, published by the dialogue controller).</summary>
    TalkTo = 3,
}

/// <summary>When a quest starts by itself (otherwise something calls <see cref="QuestLog.Start"/>).</summary>
public enum QuestAutoStart
{
    None = 0,
    /// <summary>At the start of a new game (not on loading a save).</summary>
    NewGame = 1,
    /// <summary>The first time the player enters <see cref="QuestDef.StartArea"/>.</summary>
    EnterArea = 2,
}

/// <summary>
/// Optional explicit target of an objective for the objective marker and compass (docs/objective-tracking.md). Pick one
/// way to say where: <see cref="Object"/> (an NPC id or chest id), <see cref="Marker"/> (an exit/stop digit '1'..'9' in
/// <see cref="Area"/>), a cell (<see cref="X"/>, <see cref="Y"/>, area-local, in <see cref="Area"/>), or just an
/// <see cref="Area"/>. Cell and marker fall back to the objective's own area when <see cref="Area"/> is empty.
/// </summary>
public sealed record ObjectiveAim(string Area = "", int? X = null, int? Y = null, string Object = "", string Marker = "")
{
    public bool HasCell => X.HasValue && Y.HasValue;
    /// <summary>True if it names a spot (object, marker or cell) rather than just an area.</summary>
    public bool IsPositional => !string.IsNullOrEmpty(Object) || !string.IsNullOrEmpty(Marker) || HasCell;
    public bool IsEmpty => string.IsNullOrEmpty(Area) && !X.HasValue && !Y.HasValue && string.IsNullOrEmpty(Object) && string.IsNullOrEmpty(Marker);
}

/// <param name="Area">KillCount / CollectItem only: count only in this area (empty = anywhere).</param>
/// <param name="Text">Journal line; empty = generated (<see cref="QuestText.Describe"/>).</param>
/// <param name="Aim">Where the marker points; null/empty = the defaults (<see cref="ObjectiveTargets.Resolve"/>).</param>
public sealed record ObjectiveDef(ObjectiveKind Kind, string Target, int Count = 1, string Area = "", string Text = "", ObjectiveAim? Aim = null)
{
    /// <summary>How much progress completes it: <see cref="Count"/> (at least 1); ReachArea is always 1.</summary>
    public int Required => Kind == ObjectiveKind.ReachArea ? 1 : System.Math.Max(1, Count);
}

/// <summary>An item reward (the game has no XP or gold yet; add those here when they exist).</summary>
public sealed record RewardDef(string ItemId, int Count = 1);

public sealed record QuestDef(
    string Id,
    string Title,
    string Description,
    IReadOnlyList<ObjectiveDef> Objectives,
    IReadOnlyList<RewardDef> Rewards,
    QuestAutoStart AutoStart = QuestAutoStart.None,
    string StartArea = "",
    bool IsTestData = false);

/// <summary>
/// A story chapter: a group of quests. <paramref name="Requirements"/> is reserved and unused: how chapters gate the
/// world is not decided, so nothing reads it.
/// </summary>
public sealed record ChapterDef(string Id, string Title, IReadOnlyList<string> QuestIds, IReadOnlyList<string> Requirements);
