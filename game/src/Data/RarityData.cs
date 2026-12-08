using Game.Core.Items;
using Godot;

namespace Game.Data;

/// <summary>
/// A rarity tier, as data (resources/loot/rarities/*.tres, listed in resources/loot/loot_rules.tres): how many random
/// affixes equipment of this tier gets, how often the tier drops, and the colour of the item's name.
/// </summary>
[GlobalClass]
public partial class RarityData : Resource
{
    /// <summary>Stable id stored in save files (e.g. "magic"). Don't rename it once saves exist.</summary>
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "Common";
    /// <summary>Item name colour on the ground, in tooltips and on the slot border.</summary>
    [Export] public Color NameColor { get; set; } = new(0.92f, 0.9f, 0.85f);
    [Export(PropertyHint.Range, "0,8,1")] public int MinAffixes { get; set; } = 0;
    [Export(PropertyHint.Range, "0,8,1")] public int MaxAffixes { get; set; } = 0;
    /// <summary>Relative chance against the other tiers when equipment drops.</summary>
    [Export(PropertyHint.Range, "0,1000,0.1,or_greater")] public float Weight { get; set; } = 1f;

    public string ResolvedId => !string.IsNullOrWhiteSpace(Id) ? Id.Trim() : ResourcePath.GetFile().GetBaseName();

    public RarityDef ToDef() => new(ResolvedId, DisplayName, MinAffixes, MaxAffixes, Weight);
}
