namespace Game.Core.Tiles;

/// <summary>The 11 block/floor materials of Gridwright Isometric Tiles, in sheet order.</summary>
public enum TileMaterial
{
    Grass = 0, Autumn, Snow, Dirt, Soil, Sand, Stone, Cobble, Brick, Planks, Dungeon,
}

/// <summary>The join-aware runs on the fences sheet, one sheet row each.</summary>
public enum FenceKind
{
    WoodFence = 0, StoneWall = 1, Hedge = 2,
}

/// <summary>A tile in a TileSet: atlas source id and atlas coordinates.</summary>
public readonly record struct TileRef(int Source, int AtlasX, int AtlasY);

/// <summary>
/// Which tile of resources/tilesets/gridwright_2x.tres (built by tools/gen_gridwright_resources.py from the Gridwright
/// 2x sheets) to put in a map cell. Engine-free so the mapping is unit-tested against the sheets' JSON.
/// Sheets are 16 sprites per row, in the order of their JSON:
/// floors_2x (64x32 cells): 3 variants per material; blocks_2x (64x64): 3 blocks then 1 half block per material;
/// fences_2x (64x64): one row per <see cref="FenceKind"/>, column = join mask (0-15), then a row of gates.
/// </summary>
public static class GridwrightTiles
{
    public const int FloorSource = 0;
    public const int BlockSource = 1;
    public const int FenceSource = 2;
    /// <summary>Gridwright Isometric Harbor floors_2x (64x32): water, deep water, cobble, sand, wharf boards, 3 variants each.</summary>
    public const int HarborFloorSource = 3;

    public const int SheetColumns = 16;
    public const int FloorVariants = 3;
    public const int BlockVariants = 3;

    /// <summary>Floor material for a floor character (see <see cref="MapLegend"/>); unknown ones are grass.</summary>
    public static TileMaterial FloorMaterial(char floorGlyph) => floorGlyph switch
    {
        ',' => TileMaterial.Dirt,
        ':' => TileMaterial.Cobble,
        ';' => TileMaterial.Stone,
        '=' => TileMaterial.Planks,
        MapLegend.Sand => TileMaterial.Sand,
        _ => TileMaterial.Grass,
    };

    /// <summary>Floor tile, variant 0..2.</summary>
    public static TileRef Floor(TileMaterial material, int variant)
    {
        int i = (int)material * FloorVariants + Clamp(variant, FloorVariants);
        return new TileRef(FloorSource, i % SheetColumns, i / SheetColumns);
    }

    /// <summary>Harbor water tile (floor_water_01..03), variant 0..2. Also the floor under a dock deck.</summary>
    public static TileRef Water(int variant) => new(HarborFloorSource, Clamp(variant, FloorVariants), 0);

    /// <summary>Full block (one block, 16 px tall at 1x / 32 px at 2x), variant 0..2.</summary>
    public static TileRef Block(TileMaterial material, int variant)
    {
        int i = (int)material * (BlockVariants + 1) + Clamp(variant, BlockVariants);
        return new TileRef(BlockSource, i % SheetColumns, i / SheetColumns);
    }

    /// <summary>Half block (8 px tall at 1x).</summary>
    public static TileRef HalfBlock(TileMaterial material)
    {
        int i = (int)material * (BlockVariants + 1) + BlockVariants;
        return new TileRef(BlockSource, i % SheetColumns, i / SheetColumns);
    }

    /// <summary>Fence / low wall / hedge piece for a join mask (see <see cref="MapData.JoinMask"/>).</summary>
    public static TileRef Fence(FenceKind kind, int joinMask) => new(FenceSource, joinMask & 15, (int)kind);

    /// <summary>
    /// The wall tile for a wall character: '#' a stone block (variant by position), 'w' low stone wall, 'f' wooden
    /// fence, 'h' hedge (the last three by join mask). Null for anything else.
    /// </summary>
    public static TileRef? Wall(char wallGlyph, int joinMask, int x, int y) => wallGlyph switch
    {
        '#' => Block(TileMaterial.Stone, MapData.FloorVariant(x, y, BlockVariants)),
        'w' => Fence(FenceKind.StoneWall, joinMask),
        'f' => Fence(FenceKind.WoodFence, joinMask),
        'h' => Fence(FenceKind.Hedge, joinMask),
        _ => null,
    };

    /// <summary>The floor tile for a cell of <paramref name="map"/> (null for void): water for water and dock decks.</summary>
    public static TileRef? FloorAt(MapData map, int x, int y)
    {
        if (map.GlyphAt(x, y) == MapLegend.RoomWall) return null; // outside the room: no floor
        char g = map.FloorGlyphAt(x, y);
        if (g == '\0') return null;
        int variant = MapData.FloorVariant(x, y, FloorVariants);
        return g == MapLegend.Water ? Water(variant) : Floor(FloorMaterial(g), variant);
    }

    /// <summary>The wall tile for a cell of <paramref name="map"/> (null if it isn't a wall).</summary>
    public static TileRef? WallAt(MapData map, int x, int y)
        => map.IsWall(x, y) && map.GlyphAt(x, y) != MapLegend.RoomWall ? Wall(map.GlyphAt(x, y), map.JoinMask(x, y), x, y) : null;

    private static int Clamp(int v, int n) => v < 0 ? 0 : v >= n ? n - 1 : v;
}
