using Godot;

namespace Game.Data;

/// <summary>One possible drop in a <see cref="LootTableData"/>.</summary>
[GlobalClass]
public partial class LootEntryData : Resource
{
    [Export] public ItemData? Item { get; set; }
    /// <summary>Relative chance against the other entries (and the table's NothingWeight).</summary>
    [Export(PropertyHint.Range, "0,100,0.1,or_greater")] public float Weight { get; set; } = 1f;
    [Export(PropertyHint.Range, "1,99,1")] public int MinCount { get; set; } = 1;
    [Export(PropertyHint.Range, "1,99,1")] public int MaxCount { get; set; } = 1;
}
