using System.Linq;
using Game.Core.Quests;
using Godot;

namespace Game.Data;

/// <summary>
/// A quest as data: id (stable, used by saves), title, description, objectives and item rewards, and when it starts
/// by itself. Setting-agnostic. Listed in a <see cref="QuestBookData"/>. See docs/quests-and-events.md.
/// </summary>
[GlobalClass]
public partial class QuestData : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string Title { get; set; } = "";
    [Export(PropertyHint.MultilineText)] public string Description { get; set; } = "";
    [Export] public Godot.Collections.Array<QuestObjectiveData> Objectives { get; set; } = new();
    [Export] public Godot.Collections.Array<QuestRewardData> Rewards { get; set; } = new();

    [ExportGroup("Start")]
    [Export] public QuestAutoStart AutoStart { get; set; } = QuestAutoStart.None;
    /// <summary>AutoStart = EnterArea: the area id whose first entry starts the quest.</summary>
    [Export] public string StartArea { get; set; } = "";

    /// <summary>Placeholder/test content, not part of the game; the journal tags it "(test)".</summary>
    [Export] public bool IsTestData { get; set; }

    public QuestDef ToCore() => new(Id.Trim(), Title, Description,
        Objectives.Where(o => o != null).Select(o => o.ToCore()).ToList(),
        Rewards.Where(r => r != null).Select(r => r.ToCore()).ToList(),
        AutoStart, StartArea.Trim(), IsTestData);
}
