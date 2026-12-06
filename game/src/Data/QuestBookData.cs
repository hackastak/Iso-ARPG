using System.Collections.Generic;
using System.Linq;
using Game.Core.Quests;
using Godot;

namespace Game.Data;

/// <summary>
/// Every quest and chapter in the game. Set on the level's QuestTracker. Sample: resources/quests/quest_book.tres.
/// A quest must be in <see cref="Quests"/> to be tracked (chapters only group them).
/// </summary>
[GlobalClass]
public partial class QuestBookData : Resource
{
    [Export] public Godot.Collections.Array<QuestData> Quests { get; set; } = new();
    [Export] public Godot.Collections.Array<ChapterData> Chapters { get; set; } = new();

    public (List<QuestDef> Quests, List<ChapterDef> Chapters) ToCore() => (
        Quests.Where(q => q != null).Select(q => q.ToCore()).ToList(),
        Chapters.Where(c => c != null).Select(c => c.ToCore()).ToList());
}
