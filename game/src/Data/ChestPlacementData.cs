using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>Where a chest stands in an area (a sub-resource of <see cref="AreaData.Chests"/>): a <see cref="ChestData"/> and a map cell.</summary>
[GlobalClass]
public partial class ChestPlacementData : Resource
{
    [Export] public ChestData? Chest { get; set; }
    [Export(PropertyHint.Range, "0,999,1")] public int CellX { get; set; }
    [Export(PropertyHint.Range, "0,999,1")] public int CellY { get; set; }

    public ChestPlacement ToCore() => new(Chest?.Id.Trim() ?? "", CellX, CellY);
}
