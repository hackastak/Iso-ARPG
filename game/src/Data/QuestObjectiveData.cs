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


    [ExportGroup("Marker target (optional)")]
    /// <summary>
    /// Where the objective marker and compass point. All empty = the defaults: TalkTo the NPC, ReachArea that area,
    /// KillCount its Area filter, CollectItem nothing. Set at most one of Object / Marker / Cell. See docs/objective-tracking.md.
    /// </summary>
    [Export] public string TargetArea { get; set; } = "";
    /// <summary>An NPC id or chest id placed in the world (looked up in Target Area if that is set, else anywhere).</summary>
    [Export] public string TargetObject { get; set; } = "";
    /// <summary>An exit or travel-stop digit 1-9 in Target Area (or the objective's own area): doors, edges, docks.</summary>
    [Export] public string TargetMarker { get; set; } = "";
    /// <summary>A map cell (area-local, like NPC and chest placements) in Target Area (or the objective's own area). (-1, -1) = unset.</summary>
    [Export] public Vector2I TargetCell { get; set; } = new(-1, -1);

    public ObjectiveAim? ToAim()
    {
        bool cell = TargetCell.X >= 0 || TargetCell.Y >= 0;
        var aim = new ObjectiveAim(TargetArea.Trim(), cell ? TargetCell.X : null, cell ? TargetCell.Y : null,
            TargetObject.Trim(), TargetMarker.Trim());
        return aim.IsEmpty ? null : aim;
    }

    public ObjectiveDef ToCore() => new(Kind, Target.Trim(), Count, Area.Trim(), Text, ToAim());
}
