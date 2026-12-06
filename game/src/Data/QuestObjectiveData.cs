using Game.Core.Quests;
using Godot;

namespace Game.Data;

/// <summary>One objective of a <see cref="QuestData"/> (a sub-resource). See docs/quests-and-events.md.</summary>
[GlobalClass]
public partial class QuestObjectiveData : Resource
{
    [Export] public ObjectiveKind Kind { get; set; } = ObjectiveKind.KillCount;
    /// <summary>KillCount: EnemyData id (e.g. "bandit"). ReachArea: AreaData id. CollectItem: ItemData id. TalkTo: NPC id.</summary>
    [Export] public string Target { get; set; } = "";
    /// <summary>How many (kills, items, talks); ReachArea is always 1.</summary>
    [Export(PropertyHint.Range, "1,999,1")] public int Count { get; set; } = 1;
    /// <summary>KillCount / CollectItem only: count only in this area id (empty = anywhere).</summary>
    [Export] public string Area { get; set; } = "";
    /// <summary>Journal line; empty = generated from the ids.</summary>
    [Export] public string Text { get; set; } = "";

    public ObjectiveDef ToCore() => new(Kind, Target.Trim(), Count, Area.Trim(), Text);
}
