namespace Game.Core;

/// <summary>
/// The characters a text map may use (engine-free). <see cref="MapData.Parse"/> uses this to decide what each cell is;
/// the level builder decides how it looks.
/// <list type="bullet">
/// <item>' ' or '_': void (outside the playable area).</item>
/// <item>Floors (walkable): '.' grass, ',' dirt, ':' cobblestone, ';' flagstone, '=' wooden planks.</item>
/// <item>Walls (block walking and sight, one tile with collision): '#' stone block, 'w' low stone wall, 'f' wooden
/// fence, 'h' hedge. Walls, fences and hedges join to the walls next to them.</item>
/// <item>'|': room wall (interiors). Blocks like a wall but has no tile and no floor: the level draws the area's
/// interior wall pieces on the edges of the room cells next to it (Game.Core.World.InteriorWalls).</item>
/// <item>'P' player start and 'e' enemy spawn (on floor).</item>
/// <item>'1'..'9': exit markers. Walkable floor cells; all cells with the same digit form one exit (or entrance) of
/// the area, which the area's data connects to another area. Walking onto one (or pressing E on a door) leaves the
/// area.</item>
/// <item>Props: any other lower-case letter. A prop stands in the middle of one floor cell and blocks a small diamond
/// there (e.g. 'o' rock, 't' oak, 'x' campfire). Which art a letter gets is data (PropData resources).</item>
/// <item>Large objects: any other upper-case letter (e.g. 'C' cottage, 'O' well). Fill the object's whole footprint
/// with its letter (a 2x2 cottage is "CC" over "CC"); every cell of it blocks walking and sight. Adjacent cells with
/// the same letter form one rectangle, so keep two objects of the same kind apart.</item>
/// </list>
/// </summary>
public static class MapLegend
{
    public const char PlayerStart = 'P';
    public const char EnemySpawn = 'e';
    public const char DefaultFloor = '.';

    public static bool IsVoid(char c) => c is ' ' or '_';

    public static bool IsFloor(char c) => c is '.' or ',' or ':' or ';' or '=';

    public const char RoomWall = '|';

    public static bool IsWall(char c) => c is '#' or 'w' or 'f' or 'h' or RoomWall;

    public static bool IsProp(char c) => c is >= 'a' and <= 'z' && c != EnemySpawn && !IsWall(c);

    public static bool IsExit(char c) => c is >= '1' and <= '9';

    public static bool IsObject(char c) => c is >= 'A' and <= 'Z' && c != PlayerStart;
}
