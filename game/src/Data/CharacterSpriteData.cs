using Godot;

namespace Game.Data;

/// <summary>
/// Which Gridwright character sheet a character uses (player, enemies). Points at the character's JSON
/// (e.g. res://art/gridwright/characters/knight/knight.json); the animation PNGs are found next to it by the names in
/// the JSON. Samples: resources/characters/knight.tres (player), skeleton.tres (Bandit).
/// To use another Gridwright character: copy its 2x sheets folder (add it to CHARACTERS in
/// tools/gen_gridwright_resources.py and re-run it), make a copy of one of these resources and point it at the new JSON.
/// </summary>
[GlobalClass]
public partial class CharacterSpriteData : Resource
{
    [Export(PropertyHint.File, "*.json")] public string SheetJson { get; set; } = "";

    /// <summary>Flat shadow under the feet (Gridwright Effects/2x/shadow.png).</summary>
    [Export] public Texture2D? Shadow { get; set; }
    [Export(PropertyHint.Range, "0,1,0.01")] public float ShadowOpacity { get; set; } = 0.35f;

    /// <summary>Height of the head above the feet in pixels (health bars, damage numbers go above it).</summary>
    [Export(PropertyHint.Range, "0,256,1")] public float HeadHeight { get; set; } = 68f;

    [ExportGroup("Playback")]
    /// <summary>Walk/run play faster or slower with speed to limit foot sliding, within these bounds.</summary>
    [Export(PropertyHint.Range, "0.1,1,0.05")] public float MinPlaybackScale { get; set; } = 0.5f;
    [Export(PropertyHint.Range, "1,5,0.05")] public float MaxPlaybackScale { get; set; } = 2f;
    /// <summary>Speed (px/s) from which the run cycle is used instead of walk. -1 = halfway between the sheet's walk and run speeds.</summary>
    [Export(PropertyHint.Range, "-1,1000,1")] public float RunThreshold { get; set; } = -1f;
}
