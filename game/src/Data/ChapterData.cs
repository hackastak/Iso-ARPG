using System.Linq;
using Game.Core.Quests;
using Godot;

namespace Game.Data;

/// <summary>
/// A story chapter: a group of quests. <see cref="Requirements"/> is reserved and unused: how chapters gate the world
/// is not decided yet, so nothing reads it. Listed in a <see cref="QuestBookData"/>.
/// </summary>
[GlobalClass]
public partial class ChapterData : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string Title { get; set; } = "";
    [Export] public Godot.Collections.Array<QuestData> Quests { get; set; } = new();
    /// <summary>Reserved for chapter gating (undecided); unused.</summary>
    [Export] public Godot.Collections.Array<string> Requirements { get; set; } = new();

    public ChapterDef ToCore() => new(Id.Trim(), Title,
        Quests.Where(q => q != null).Select(q => q.Id.Trim()).ToList(), Requirements.ToList());
}
