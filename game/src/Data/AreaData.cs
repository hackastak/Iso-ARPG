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
    /// <summary>Art for this area's map letters; empty = the level's (outdoor) set. Interiors use interior_props.tres.</summary>
    [Export] public PropSetData? Props { get; set; }
    /// <summary>Interior wall sprites for the map's room walls ('|'); empty = they only block (no art).</summary>
    [Export] public WallFinishData? Walls { get; set; }
    /// <summary>NPCs standing in this area (each on a plain floor cell of the map). See docs/dialogue.md.</summary>
    [Export] public Godot.Collections.Array<NpcPlacementData> Npcs { get; set; } = new();
    /// <summary>Openable chests in this area (each on a plain floor cell). See docs/chests.md.</summary>
    [Export] public Godot.Collections.Array<ChestPlacementData> Chests { get; set; } = new();

    [ExportGroup("Audio")]
    /// <summary>Background music: entering the area crossfades to it. Empty = keep whatever is playing. See docs/audio.md.</summary>
    [Export] public MusicData? Music { get; set; }
    /// <summary>Music while an enemy is after the player in this area. Empty = the sound library's default combat track (none there = no combat music).</summary>
    [Export] public MusicData? CombatMusic { get; set; }
    /// <summary>Cue id for the player's footsteps here ("" = the outdoor "footstep"; dock decks always use "footstep_deck").</summary>
    [Export] public string FootstepCue { get; set; } = "";

    public AreaDef ToCore()
    {
        var exits = new List<AreaExitDef>();
        foreach (AreaExitData e in Exits)
            if (e != null) exits.Add(e.ToCore());
        return new AreaDef(Id, DisplayName, exits);
    }
}
