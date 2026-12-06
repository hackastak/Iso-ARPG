using Game.Core.Npcs;
using Godot;

namespace Game.Data;

/// <summary>Where an NPC stands in an area (a sub-resource of <see cref="AreaData.Npcs"/>): a map cell and a facing.</summary>
[GlobalClass]
public partial class NpcPlacementData : Resource
{
    [Export] public NpcData? Npc { get; set; }
    /// <summary>Map column of the floor cell (area-local; the same x as in the map file).</summary>
    [Export(PropertyHint.Range, "0,999,1")] public int CellX { get; set; }
    /// <summary>Map row of the floor cell.</summary>
    [Export(PropertyHint.Range, "0,999,1")] public int CellY { get; set; }
    /// <summary>0 E, 1 SE, 2 S, 3 SW, 4 W, 5 NW, 6 N, 7 NE (screen directions).</summary>
    [Export(PropertyHint.Range, "0,7,1")] public int Facing { get; set; } = 3;

    public NpcPlacement ToCore() => new(Npc?.Id.Trim() ?? "", CellX, CellY, Facing);
}
