using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>
/// One named exit of an <see cref="AreaData"/>, which is also the entrance of the same name. The map cells holding
/// <see cref="Marker"/> (a digit 1-9) trigger it; it leads to exit <see cref="TargetExit"/> of area
/// <see cref="TargetArea"/>, whose marker cells are where the player arrives. Connections should be two-way
/// (the target exit points back), which tools/check_scenes.py and the tests check.
/// </summary>
[GlobalClass]
public partial class AreaExitData : Resource
{
    /// <summary>Name, unique within the area (e.g. "east_road").</summary>
    [Export] public string Name { get; set; } = "";
    /// <summary>Map digit 1-9 marking this exit's cells.</summary>
    [Export] public string Marker { get; set; } = "1";
    /// <summary><see cref="AreaData.Id"/> of the area it leads to.</summary>
    [Export] public string TargetArea { get; set; } = "";
    /// <summary>Name of the exit in the target area where the player arrives.</summary>
    [Export] public string TargetExit { get; set; } = "";

    public AreaExitDef ToCore() => new(Name, Marker.Length > 0 ? Marker[0] : '\0', TargetArea, TargetExit);
}
