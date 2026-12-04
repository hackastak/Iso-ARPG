using System.Collections.Generic;
using System.Numerics;

namespace Game.Core.World;

/// <summary>Interior wall sprite kinds (Gridwright Isometric Interiors): full on back edges, low (cut-away) on front.</summary>
public enum InteriorWallPiece
{
    /// <summary>Full wall on the cell's edge towards y - 1 (screen up-right).</summary>
    Ne,
    /// <summary>Full wall on the cell's edge towards x - 1 (screen up-left).</summary>
    Nw,
    Corner,
    NeLow,
    NwLow,
    CornerLow,
    /// <summary>A gap in a low wall (a doorway) on the edge towards y - 1.</summary>
    NeDoorLow,
    NwDoorLow,
}

public readonly record struct WallPieceAt(int X, int Y, InteriorWallPiece Piece);

/// <summary>
/// Where interior wall sprites go, from the room-wall cells ('|') of a map. A room cell is any non-void cell that
/// isn't a room wall. Following the Gridwright Interiors rules (walls stand on a cell's back edges):
/// <list type="bullet">
/// <item>a room cell with a room wall behind it (y - 1 or x - 1) gets a full ne / nw piece (both: a corner);</item>
/// <item>a room wall in front of a room cell (it is the room cell's y + 1 or x + 1 neighbour) gets a low ne / nw piece
/// on its own back edge, so the room stays visible;</item>
/// <item>an exit marker set into a front wall (room walls on both sides of it along the wall) is a doorway: it gets a
/// low doorway piece and counts as neither room nor wall.</item>
/// </list>
/// Collision, navigation and sight come from the room-wall cells themselves (they are wall cells).
/// </summary>
public static class InteriorWalls
{
    public static bool IsLow(InteriorWallPiece p) => p >= InteriorWallPiece.NeLow;

    public static List<WallPieceAt> Pieces(MapData m)
    {
        var r = new List<WallPieceAt>();
        bool Wall(int x, int y) => m.GlyphAt(x, y) == MapLegend.RoomWall;
        // A doorway: an exit marker set into a wall line (room walls on both sides of it).
        bool Doorway(int x, int y) => m.ExitAt(x, y) != null && (Wall(x - 1, y) && Wall(x + 1, y) || Wall(x, y - 1) && Wall(x, y + 1));
        bool Room(int x, int y) => !MapLegend.IsVoid(m.GlyphAt(x, y)) && !Wall(x, y) && !Doorway(x, y);
        for (int y = 0; y < m.Height; y++)
        for (int x = 0; x < m.Width; x++)
        {
            if (Doorway(x, y))
                r.Add(new(x, y, Wall(x - 1, y) ? InteriorWallPiece.NeDoorLow : InteriorWallPiece.NwDoorLow));
            else if (Room(x, y))
            {
                bool ne = Wall(x, y - 1), nw = Wall(x - 1, y);
                if (ne && nw) r.Add(new(x, y, InteriorWallPiece.Corner));
                else if (ne) r.Add(new(x, y, InteriorWallPiece.Ne));
                else if (nw) r.Add(new(x, y, InteriorWallPiece.Nw));
            }
            else if (Wall(x, y))
            {
                bool ne = Room(x, y - 1), nw = Room(x - 1, y);
                if (ne && nw) r.Add(new(x, y, InteriorWallPiece.CornerLow));
                else if (ne) r.Add(new(x, y, InteriorWallPiece.NeLow));
                else if (nw) r.Add(new(x, y, InteriorWallPiece.NwLow));
            }
        }
        return r;
    }

    /// <summary>The cell's back (top) corner in world pixels: where a piece's anchor goes.</summary>
    public static Vector2 BackCorner(int x, int y) => MapData.CellToWorld(x, y) - new Vector2(0, IsoMath.TileHeight * 0.5f);

    /// <summary>
    /// Where the piece's node sits for Y-sorting. Full pieces and doorways sort at the back corner (everything in the
    /// room is in front of them); low front pieces sort at their cell's centre, the front-most point of the room cell
    /// behind them, so characters in the room are drawn behind them.
    /// </summary>
    public static Vector2 SortPoint(WallPieceAt p)
        => IsLow(p.Piece) && p.Piece is not (InteriorWallPiece.NeDoorLow or InteriorWallPiece.NwDoorLow)
            ? MapData.CellToWorld(p.X, p.Y)
            : BackCorner(p.X, p.Y);
}
