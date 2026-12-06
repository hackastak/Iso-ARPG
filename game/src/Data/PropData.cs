using Godot;

namespace Game.Data;

/// <summary>
/// What one map letter looks like: a Gridwright object sprite (tree, prop, building) and its shadow. Lower-case letters
/// are props (one cell, small blocking diamond), upper-case letters are large objects whose letter fills their whole
/// footprint in the map (see Game.Core.MapLegend). The ones in resources/props/gridwright/ are written by
/// tools/gen_gridwright_resources.py from the pack's isometric.json; add or edit them in the editor freely.
/// </summary>
[GlobalClass]
public partial class PropData : Resource
{
    /// <summary>The map character this applies to (one letter).</summary>
    [Export] public string Glyph { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
    /// <summary>Gridwright sprite name, for reference.</summary>
    [Export] public string SpriteName { get; set; } = "";

    [ExportGroup("Sprite")]
    [Export] public Texture2D? Texture { get; set; }
    /// <summary>Optional animation (e.g. campfire): cycles through these instead of <see cref="Texture"/>.</summary>
    [Export] public Godot.Collections.Array<Texture2D> Frames { get; set; } = new();
    [Export(PropertyHint.Range, "0,60,0.5")] public float Fps { get; set; } = 6f;
    /// <summary>
    /// Vertical bob in pixels (0 = none): the sprite eases this far up and down. Used for moored boats, which keep a
    /// still frame (oars don't row) and bob like a buoy. The shadow stays put.
    /// </summary>
    [Export(PropertyHint.Range, "0,16,0.5")] public float Bob { get; set; } = 0f;
    /// <summary>Seconds for one up-and-down cycle; the buoy's 4 frames at 6 fps are 2/3 s.</summary>
    [Export(PropertyHint.Range, "0.1,4,0.05")] public float BobPeriod { get; set; } = 2f / 3f;
    /// <summary>
    /// Pixel of the sprite that goes on the back (top) corner of the footprint's first cell, in world pixels
    /// (Gridwright isometric.json anchor x 2 for the 2x art).
    /// </summary>
    [Export] public Vector2 Anchor { get; set; }
    /// <summary>Cells along grid x (screen down-right) and grid y (screen down-left).</summary>
    [Export] public Vector2I Footprint { get; set; } = Vector2I.One;

    [ExportGroup("Shadow")]
    [Export] public Texture2D? Shadow { get; set; }
    [Export] public Vector2 ShadowAnchor { get; set; }
    [Export(PropertyHint.Range, "0,1,0.01")] public float ShadowOpacity { get; set; } = 0.35f;
}
