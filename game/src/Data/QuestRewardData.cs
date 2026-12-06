using Game.Core.Quests;
using Godot;

namespace Game.Data;

/// <summary>An item reward of a <see cref="QuestData"/> (a sub-resource). The game has no XP or gold yet.</summary>
[GlobalClass]
public partial class QuestRewardData : Resource
{
    /// <summary>Must be listed in resources/items/item_database.tres (the bag looks items up there).</summary>
    [Export] public ItemData? Item { get; set; }
    [Export(PropertyHint.Range, "1,999,1")] public int Count { get; set; } = 1;

    public RewardDef ToCore() => new(Item?.ResolvedId ?? "", Count);
}
