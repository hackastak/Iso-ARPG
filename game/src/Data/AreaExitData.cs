using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>
/// One named exit of an <see cref="AreaData"/>, which is also the entrance of the same name. The map cells holding
/// <see cref="Marker"/> (a digit 1-9) trigger it; it leads to exit <see cref="TargetExit"/> of area
/// <see cref="TargetArea"/>, whose marker cells are where the player arrives. Connections should be two-way
/// (the target exit points back), which tools/check_scenes.py and the tests check.
/// See docs/phase5-open-world.md for seamless joins vs swaps.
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
    /// <summary>
    /// On: an outdoor join. Both areas stay loaded side by side, laid out so this exit's marker cells sit on the
    /// target exit's marker cells (the maps overlap there), and the player just walks across. Off: a hard swap
    /// (walking onto the marker unloads this area and builds the target). Both ends of a link must agree.
    /// </summary>
    [Export] public bool Seamless { get; set; }
    /// <summary>
    /// Swap exits only. Walk: stepping onto the marker leaves (map edges, an interior's doorway). Interact: pressing E
    /// on the marker leaves, which is how building doors work; put the marker on the cell in front of the door.
    /// </summary>
    [Export] public ExitUse Use { get; set; } = ExitUse.Walk;

    public AreaExitDef ToCore() => new(Name, Marker.Length > 0 ? Marker[0] : '\0', TargetArea, TargetExit, Seamless, Use);
}
