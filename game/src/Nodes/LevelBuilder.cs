using System.Collections.Generic;
using Game.Core;
using Game.Core.Tiles;
using Game.Data;
using Game.Nodes.Enemies;
using Game.Nodes.Visual;
using Godot;

namespace Game.Nodes;

/// <summary>Which tiles <see cref="LevelBuilder"/> paints. Both layers' tile_set must be the matching TileSet.</summary>
public enum TileStyle
{
    /// <summary>resources/tilesets/gridwright_2x.tres (Gridwright Isometric Tiles, 2x). Floors by map letter, walls
    /// by letter and joins (see Game.Core.Tiles.GridwrightTiles).</summary>
    Gridwright = 0,
    /// <summary>resources/tilesets/iso_placeholder.tres (generated placeholder tiles): one floor, one wall.</summary>
    Placeholder = 1,
}

/// <summary>
/// Builds a level at runtime from a plain-text map (<see cref="MapData"/>): fills the floor and wall
/// TileMapLayers, spawns props, large objects and enemies, places the player, bakes the NavigationRegion2D and sets
/// camera limits. All the map logic lives in Game.Core; this node only talks to the engine.
/// </summary>
public partial class LevelBuilder : Node2D
{
    /// <summary>Text map. See <see cref="MapData"/> for the legend.</summary>
    [Export(PropertyHint.File, "*.txt")] public string MapPath { get; set; } = "res://data/maps/test_map.txt";

    // NOTE: Godot's TileMapLayer puts the centre of cell (0,0) at (32,16) for 64x32 diamond-down tiles (the cell's
    // bounding box starts at the origin). Both layers are therefore positioned at (-32,-16) in the scene so cell (x,y)
    // is centred on MapData.CellToWorld(x, y), the same projection the pure-C# core uses.
    [Export] public TileMapLayer? Floor { get; set; }
    [Export] public TileMapLayer? Walls { get; set; }
    [Export] public NavigationRegion2D? NavRegion { get; set; }
    [Export] public Node2D? Player { get; set; }
    [Export] public Camera2D? Camera { get; set; }

    /// <summary>Tile art to paint; must match the TileSet on <see cref="Floor"/> and <see cref="Walls"/>.</summary>
    [Export] public TileStyle Style { get; set; } = TileStyle.Gridwright;

    /// <summary>Art for map letters (props and large objects). Default: resources/props/gridwright_props.tres.</summary>
    [Export] public PropSetData? Props { get; set; }

    /// <summary>Fallback scene for a prop letter that has no entry in <see cref="Props"/> (the old grey pillar).</summary>
    [Export] public PackedScene? PillarScene { get; set; }

    /// <summary>Scene instanced for each 'e' in the map (scenes/enemies/Enemy.tscn).</summary>
    [Export] public PackedScene? EnemyScene { get; set; }

    /// <summary>Optional: overrides the EnemyData of every spawned enemy (leave empty to use the scene's own).</summary>
    [Export] public EnemyData? EnemyOverride { get; set; }

    /// <summary>
    /// Navigation agent radius in pixels. The player's feet are a 9 px wide (4.5 px tall) ellipse; 10 px is
    /// slightly conservative so paths never graze walls. (2D nav is not iso-aware, so this is a circle in screen space.)
    /// </summary>
    [Export(PropertyHint.Range, "0,64,0.5")] public float AgentRadius { get; set; } = 10f;

    /// <summary>Extra pixels around the map that the camera may show.</summary>
    [Export(PropertyHint.Range, "0,512,1")] public int CameraMargin { get; set; } = 96;

    // Placeholder tile atlas coordinates; see resources/tilesets/iso_placeholder.tres.
    private const int PlaceholderFloorSource = 0;
    private const int PlaceholderFloorVariants = 4;
    private const int PlaceholderWallSource = 1;

    public MapData? Map { get; private set; }

    public override void _Ready()
    {
        using var file = FileAccess.Open(MapPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushError($"LevelBuilder: cannot open map '{MapPath}' ({FileAccess.GetOpenError()}).");
            return;
        }

        Map = MapData.Parse(file.GetAsText());
        BuildTiles(Map);
        SpawnProps(Map);
        SpawnObjects(Map);
        PlacePlayer(Map);
        SpawnEnemies(Map);
        BakeNavigation(Map);
        SetCameraLimits(Map);
    }

    private void BuildTiles(MapData map)
    {
        Floor?.Clear();
        Walls?.Clear();
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
        {
            var cell = new Vector2I(x, y);
            if (Style == TileStyle.Placeholder)
            {
                switch (map.GetCell(x, y))
                {
                    case CellKind.Floor:
                    case CellKind.Object:
                        Floor?.SetCell(cell, PlaceholderFloorSource,
                            new Vector2I(MapData.FloorVariant(x, y, PlaceholderFloorVariants), 0));
                        break;
                    case CellKind.Wall:
                        Walls?.SetCell(cell, PlaceholderWallSource, Vector2I.Zero);
                        break;
                }
                continue;
            }
            // Gridwright: a floor under every non-void cell (fences, hedges and props don't cover the whole diamond).
            if (GridwrightTiles.FloorAt(map, x, y) is { } f)
                Floor?.SetCell(cell, f.Source, new Vector2I(f.AtlasX, f.AtlasY));
            if (GridwrightTiles.WallAt(map, x, y) is { } w)
                Walls?.SetCell(cell, w.Source, new Vector2I(w.AtlasX, w.AtlasY));
        }
    }

    private void SpawnProps(MapData map)
    {
        Vector2[] footprint = ToGodot(MapData.PropFootprint(0, 0));
        foreach (MapProp prop in map.Props)
        {
            Node2D? node = null;
            if (Props?.Find(prop.Kind) is { } data)
                node = PropInstance.Create(data, 1, 1, footprint);
            else if (PillarScene?.Instantiate() is Node2D pillar)
                node = pillar;
            if (node == null)
            {
                GD.PushWarning($"LevelBuilder: no PropData for map letter '{prop.Kind}' and no PillarScene.");
                continue;
            }
            node.Name = $"Prop_{prop.Kind}_{prop.X}_{prop.Y}";
            node.Position = ToGodot(MapData.CellToWorld(prop.X, prop.Y));
            AddChild(node); // direct child of the y-sorted level so it sorts against walls and the player
        }
    }

    /// <summary>
    /// Large objects (upper-case letters): one node per rectangle, placed and Y-sorted at the middle of the footprint,
    /// blocking the whole footprint. Nav and line of sight already treat these cells as blocked (CellKind.Object).
    /// </summary>
    private void SpawnObjects(MapData map)
    {
        foreach (MapObject obj in map.Objects)
        {
            Vector2 center = ToGodot(MapData.ObjectCenter(obj));
            Vector2[] outline = ToGodot(MapData.ObjectFootprint(obj));
            for (int i = 0; i < outline.Length; i++) outline[i] -= center;

            PropData? data = Props?.Find(obj.Kind);
            if (data == null)
                GD.PushWarning($"LevelBuilder: no PropData for map letter '{obj.Kind}'; its cells only block.");
            else if (data.Footprint != new Vector2I(obj.Width, obj.Height))
                GD.PushWarning($"LevelBuilder: '{obj.Kind}' at ({obj.X},{obj.Y}) is {obj.Width}x{obj.Height} cells in the map " +
                               $"but {data.DisplayName} is {data.Footprint.X}x{data.Footprint.Y}.");

            StaticBody2D node = data != null
                ? PropInstance.Create(data, obj.Width, obj.Height, outline)
                : new StaticBody2D { CollisionLayer = CollisionLayers.World, CollisionMask = 0 };
            if (data == null) node.AddChild(new CollisionPolygon2D { Polygon = outline });
            node.Name = $"Object_{obj.Kind}_{obj.X}_{obj.Y}";
            node.Position = center;
            AddChild(node);
        }
    }

    private void SpawnEnemies(MapData map)
    {
        // The PathProbe self-test drives the player around and must not be interrupted by enemies.
        if (PathProbe.HasUserArg("--no-enemies") || PathProbe.HasUserArg("--probe"))
        {
            GD.Print("LevelBuilder: enemies disabled by launch argument.");
            return;
        }
        if (EnemyScene == null)
        {
            if (map.EnemySpawns.Count > 0) GD.PushWarning("LevelBuilder: map has enemy spawns but EnemyScene is not set.");
            return;
        }
        foreach (MapSpawn spawn in map.EnemySpawns)
        {
            if (EnemyScene.Instantiate() is not Enemy enemy) continue;
            enemy.Name = $"Enemy_{spawn.X}_{spawn.Y}";
            enemy.Position = ToGodot(MapData.CellToWorld(spawn.X, spawn.Y));
            enemy.Map = map;
            if (EnemyOverride != null) enemy.Data = EnemyOverride;
            AddChild(enemy); // direct child of the y-sorted level, like the pillars and the player
        }
        GD.Print($"LevelBuilder: spawned {map.EnemySpawns.Count} enemies.");
    }

    private void PlacePlayer(MapData map)
    {
        if (Player is Player p) p.Map = map; // for the stuck-in-a-gap safety net
        if (Player != null && map.PlayerStart is { } s)
            Player.Position = ToGodot(MapData.CellToWorld(s.X, s.Y));
    }

    /// <summary>
    /// Bakes one NavigationPolygon: the whole grid is traversable, every non-floor cell and every prop
    /// footprint is an obstruction, and the agent radius pushes paths away from all of them.
    /// </summary>
    private void BakeNavigation(MapData map)
    {
        if (NavRegion == null) return;

        var geometry = new NavigationMeshSourceGeometryData2D();
        geometry.AddTraversableOutline(ToGodot(map.GridOutline()));

        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
            if (map.GetCell(x, y) != CellKind.Floor)
                geometry.AddObstructionOutline(ToGodot(MapData.CellDiamond(x, y)));

        foreach (MapProp prop in map.Props)
            geometry.AddObstructionOutline(ToGodot(MapData.PropFootprint(prop.X, prop.Y)));

        var polygon = new NavigationPolygon { AgentRadius = AgentRadius };
        NavigationServer2D.BakeFromSourceGeometryData(polygon, geometry);
        NavRegion.NavigationPolygon = polygon;
        GD.Print($"LevelBuilder: baked navigation, {polygon.GetPolygonCount()} polygons, agent radius {AgentRadius}.");
    }

    private void SetCameraLimits(MapData map)
    {
        if (Camera == null) return;
        (System.Numerics.Vector2 min, System.Numerics.Vector2 max) = map.WorldBounds();
        Camera.LimitLeft = (int)min.X - CameraMargin;
        Camera.LimitTop = (int)min.Y - CameraMargin;
        Camera.LimitRight = (int)max.X + CameraMargin;
        Camera.LimitBottom = (int)max.Y + CameraMargin;
    }

    private static Vector2 ToGodot(System.Numerics.Vector2 v) => new(v.X, v.Y);

    private static Vector2[] ToGodot(System.Numerics.Vector2[] pts)
    {
        var result = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++) result[i] = ToGodot(pts[i]);
        return result;
    }
}
