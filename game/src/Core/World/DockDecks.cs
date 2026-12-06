using System.Collections.Generic;

namespace Game.Core.World;

/// <summary>
/// The dock deck sprites of Gridwright Isometric Harbor: plank decks laid one way or the other, and pier ends (a deck
/// with a bollard and a ladder) facing the open water. Names follow the pack (ne = towards row - 1, nw = col - 1,
/// se = col + 1, sw = row + 1).
/// </summary>
public enum DeckPiece
{
    /// <summary>Plank deck of a pier that runs along grid x (screen down-right).</summary>
    Nesw = 0,
    /// <summary>Plank deck of a pier that runs along grid y (screen down-left).</summary>
    Nwse = 1,
    EndNe = 2,
    EndNw = 3,
    EndSe = 4,
    EndSw = 5,
}

/// <summary>A deck piece on a map cell.</summary>
public readonly record struct DeckPieceAt(DeckPiece Piece, int X, int Y);

/// <summary>
/// Which deck piece goes on each dock deck cell (<see cref="MapData.IsDeck"/>: '+' and anything walkable out on a pier),
/// engine-free. A pier runs along the axis with the longer straight run of deck cells through the cell (ties: along y).
/// A cell whose walkable neighbour is behind it on that axis and that has nothing walkable in front is the pier's end,
/// facing the water; every other deck cell is plain planks.
/// </summary>
public static class DockDecks
{
    public static DeckPiece? PieceAt(MapData map, int x, int y)
    {
        if (!map.IsDeck(x, y)) return null;
        bool alongY = Run(map, x, y, 0, 1) >= Run(map, x, y, 1, 0);
        if (alongY)
        {
            bool back = Walkable(map, x, y - 1), front = Walkable(map, x, y + 1);
            if (back && !front) return DeckPiece.EndSw;
            if (front && !back) return DeckPiece.EndNe;
            return DeckPiece.Nwse;
        }
        bool left = Walkable(map, x - 1, y), right = Walkable(map, x + 1, y);
        if (left && !right) return DeckPiece.EndSe;
        if (right && !left) return DeckPiece.EndNw;
        return DeckPiece.Nesw;
    }

    /// <summary>
    /// Land floor cells that sit next to a deck (4-neighbour). The level draws the land tile again on these, above the
    /// deck posts, so the posts are hidden by the ground where a pier meets the shore.
    /// </summary>
    public static List<(int X, int Y)> LandCovers(MapData map)
    {
        var result = new List<(int X, int Y)>();
        var seen = new HashSet<(int, int)>();
        foreach (DeckPieceAt d in Pieces(map))
        {
            foreach ((int dx, int dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
            {
                int x = d.X + dx, y = d.Y + dy;
                if (!seen.Add((x, y))) continue;
                if (map.GetCell(x, y) == CellKind.Floor && !map.IsDeck(x, y)) result.Add((x, y));
            }
        }
        result.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        return result;
    }

    /// <summary>Every deck piece of the map, in reading order.</summary>
    public static List<DeckPieceAt> Pieces(MapData map)
    {
        var result = new List<DeckPieceAt>();
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
            if (PieceAt(map, x, y) is { } p) result.Add(new DeckPieceAt(p, x, y));
        return result;
    }

    /// <summary>Floor cells (walkable, or a prop on floor) connect a pier: land, decks and markers.</summary>
    private static bool Walkable(MapData map, int x, int y) => map.GetCell(x, y) == CellKind.Floor;

    private static int Run(MapData map, int x, int y, int dx, int dy)
    {
        int n = 1;
        for (int k = 1; map.IsDeck(x + dx * k, y + dy * k); k++) n++;
        for (int k = 1; map.IsDeck(x - dx * k, y - dy * k); k++) n++;
        return n;
    }
}
