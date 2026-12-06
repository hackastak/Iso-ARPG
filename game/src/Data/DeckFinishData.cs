using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>
/// The dock deck sprites (Gridwright Isometric Harbor, 2x) drawn on dock deck cells ('+' and anything walkable out on a
/// pier; see <see cref="DockDecks"/>). The pack's decks stand on posts; the level draws them <see cref="Lift"/> px lower
/// so the planks are at ground level where the player walks and the posts reach down into the water. Written by
/// tools/gen_gridwright_resources.py: resources/harbor/dock_deck.tres. Set on the level (<c>LevelBuilder.Decks</c>).
/// </summary>
[GlobalClass]
public partial class DeckFinishData : Resource
{
    [Export] public Texture2D? Nesw { get; set; }
    [Export] public Texture2D? Nwse { get; set; }
    [Export] public Texture2D? EndNe { get; set; }
    [Export] public Texture2D? EndNw { get; set; }
    [Export] public Texture2D? EndSe { get; set; }
    [Export] public Texture2D? EndSw { get; set; }
    /// <summary>Pixel of a piece that goes on its cell's back corner (at the deck's height in the sprite).</summary>
    [Export] public Vector2 Anchor { get; set; }
    /// <summary>How high the deck stands in the sprite, in px; it is drawn this much lower.</summary>
    [Export] public float Lift { get; set; }

    public Texture2D? Get(DeckPiece piece) => piece switch
    {
        DeckPiece.Nesw => Nesw,
        DeckPiece.Nwse => Nwse,
        DeckPiece.EndNe => EndNe,
        DeckPiece.EndNw => EndNw,
        DeckPiece.EndSe => EndSe,
        DeckPiece.EndSw => EndSw,
        _ => null,
    };
}
