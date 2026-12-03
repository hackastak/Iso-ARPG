using System.Collections.Generic;
using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>
/// An area of the open world: a text map (see Game.Core.MapData for the legend) plus its named exits. Setting-agnostic:
/// what the area looks like comes from the map letters and the level's prop set. Samples: resources/world/areas/.
/// </summary>
[GlobalClass]
public partial class AreaData : Resource
{
    /// <summary>Stable id used by exits and saves (don't rename once saves exist).</summary>
    [Export] public string Id { get; set; } = "";
    /// <summary>Shown when the player enters.</summary>
    [Export] public string DisplayName { get; set; } = "";
    [Export(PropertyHint.File, "*.txt")] public string MapPath { get; set; } = "";
    [Export] public Godot.Collections.Array<AreaExitData> Exits { get; set; } = new();

    public AreaDef ToCore()
    {
        var exits = new List<AreaExitDef>();
        foreach (AreaExitData e in Exits)
            if (e != null) exits.Add(e.ToCore());
        return new AreaDef(Id, DisplayName, exits);
    }
}
