using Game.Core.Npcs;
using Godot;

namespace Game.Data;

/// <summary>
/// A non-hostile character: id (stable; what TalkedTo events and TalkTo objectives use), display name, the Gridwright
/// character it looks like (reuses <see cref="CharacterSpriteData"/>, e.g. resources/characters/knight.tres) and its
/// dialogue. Stands in an area via <see cref="NpcPlacementData"/>. See docs/dialogue.md.
/// </summary>
[GlobalClass]
public partial class NpcData : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
    /// <summary>The character sheet to draw (reuse an existing one; the Tint tells copies apart).</summary>
    [Export] public CharacterSpriteData? Sprite { get; set; }
    /// <summary>Multiplies the sprite's colours (white = as drawn).</summary>
    [Export] public Color Tint { get; set; } = Colors.White;
    [Export] public DialogueData? Dialogue { get; set; }
    /// <summary>Ground distance (px) within which "[E] Talk to ..." shows and E talks.</summary>
    [Export(PropertyHint.Range, "16,200,1")] public float TalkRange { get; set; } = 56f;
    /// <summary>Placeholder/test content, not part of the game.</summary>
    [Export] public bool IsTestData { get; set; }

    public NpcDef ToCore() => new(Id.Trim(), DisplayName, Dialogue?.Id.Trim() ?? "");
}
