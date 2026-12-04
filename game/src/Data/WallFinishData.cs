using Game.Core.World;
using Godot;

namespace Game.Data;

/// <summary>
/// The wall sprites of one interior finish (Gridwright Isometric Interiors, 2x), drawn on the edges of room cells next
/// to a room-wall cell ('|' in the map; see <see cref="InteriorWalls"/>). Full pieces stand on a room cell's back
/// edges; low (cut-away) pieces on the front, so the room stays visible. Written by tools/gen_gridwright_resources.py;
/// samples in resources/interiors/.
/// </summary>
[GlobalClass]
public partial class WallFinishData : Resource
{
    [Export] public string Style { get; set; } = "";
    [Export] public Texture2D? Ne { get; set; }
    [Export] public Texture2D? Nw { get; set; }
    [Export] public Texture2D? Corner { get; set; }
    [Export] public Texture2D? NeLow { get; set; }
    [Export] public Texture2D? NwLow { get; set; }
    [Export] public Texture2D? CornerLow { get; set; }
    [Export] public Texture2D? NeDoorLow { get; set; }
    [Export] public Texture2D? NwDoorLow { get; set; }
    /// <summary>Pixel of a full (48 px at 1x) piece that goes on its cell's back corner.</summary>
    [Export] public Vector2 FullAnchor { get; set; }
    /// <summary>Pixel of a low (16 px at 1x) piece that goes on its cell's back corner.</summary>
    [Export] public Vector2 LowAnchor { get; set; }

    public Texture2D? Get(InteriorWallPiece piece) => piece switch
    {
        InteriorWallPiece.Ne => Ne,
        InteriorWallPiece.Nw => Nw,
        InteriorWallPiece.Corner => Corner,
        InteriorWallPiece.NeLow => NeLow,
        InteriorWallPiece.NwLow => NwLow,
        InteriorWallPiece.CornerLow => CornerLow,
        InteriorWallPiece.NeDoorLow => NeDoorLow,
        InteriorWallPiece.NwDoorLow => NwDoorLow,
        _ => null,
    };

    public Vector2 AnchorOf(InteriorWallPiece piece) => InteriorWalls.IsLow(piece) ? LowAnchor : FullAnchor;
}
