using Godot;

namespace Game.Data;

/// <summary>A set of <see cref="PropData"/>, looked up by map letter. Sample: resources/props/gridwright_props.tres.</summary>
[GlobalClass]
public partial class PropSetData : Resource
{
    [Export] public Godot.Collections.Array<PropData> Props { get; set; } = new();

    /// <summary>The prop for a map letter, or null.</summary>
    public PropData? Find(char glyph)
    {
        foreach (PropData p in Props)
            if (p != null && p.Glyph.Length > 0 && p.Glyph[0] == glyph) return p;
        return null;
    }
}
