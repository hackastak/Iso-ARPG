using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Tiles;
using Game.Core.World;
using Game.Data;
using Game.Nodes.Enemies;
using Game.Nodes.Items;
using Game.Nodes.UI;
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
/// Builds the current area at runtime from a plain-text map (<see cref="MapData"/>): fills the floor and wall
/// TileMapLayers, spawns props, large objects, enemies and ground items, places the player, bakes the
/// NavigationRegion2D and sets camera limits. With a <see cref="World"/> it is also the area loader: walking onto an
/// exit marker unloads this area (everything it spawned) and builds the target area in place, keeping the player,
/// HUD and run state. Per-area changes (defeated enemies, ground items) live in <see cref="State"/>, which the save
/// writes. All the map/world logic lives in Game.Core; this node only talks to the engine.
/// </summary>
public partial class LevelBuilder : Node2D
{
    /// <summary>Group of every node spawned for the current area (freed when it unloads).</summary>
    public const string AreaGroup = "area_content";

    /// <summary>The areas and where a new game starts (resources/world/world.tres). Empty: just build <see cref="MapPath"/>.</summary>
    [Export] public WorldData? World { get; set; }

    /// <summary>Text map used only when <see cref="World"/> is empty. See <see cref="MapData"/> for the legend.</summary>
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

    /// <summary>The area being shown (null without a <see cref="World"/>).</summary>
    public AreaData? CurrentArea { get; private set; }

    /// <summary>Run state of every area. Replaced by <see cref="LoadWorld"/>; a fresh scene (R restart) starts empty.</summary>
    public WorldState State { get; private set; } = new();

    /// <summary>Raised after an area has been built (argument: its id).</summary>
    public event Action<string>? AreaEntered;

    private readonly ExitTrigger _exitTrigger = new();
    private bool _travelling;

    public override void _Ready()
    {
        if (World != null)
        {
            if (World.Find(World.StartArea) != null)
            {
                EnterArea(World.StartArea, entrance: null, position: null, keepCurrentState: false);
                return;
            }
            GD.PushError($"LevelBuilder: start area '{World.StartArea}' is not in the WorldData; building MapPath instead.");
        }
        if (LoadMap(MapPath) is { } map) Build(map, defeated: null, ground: null, playerAt: null);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Map == null || CurrentArea == null || World == null || _travelling) return;
        if (Player == null || (Player is Player { IsDead: true })) return;
        char? fired = _exitTrigger.Update(Map.ExitAt(new System.Numerics.Vector2(Player.Position.X, Player.Position.Y)));
        if (fired is not { } marker) return;
        AreaExitDef? exit = CurrentArea.ToCore().ExitByMarker(marker);
        if (exit == null)
        {
            GD.PushWarning($"LevelBuilder: map marker '{marker}' in area '{CurrentArea.Id}' has no exit in its AreaData.");
            return;
        }
        _travelling = true;
        // Deferred: never free physics bodies (or rebuild nav) in the middle of a physics step.
        Callable.From(() => Travel(exit)).CallDeferred();
    }

    private void Travel(AreaExitDef exit)
    {
        _travelling = false;
        if (!EnterArea(exit.TargetArea, exit.TargetExit, position: null, keepCurrentState: true))
            Hud.Message("The way is blocked"); // bad data; the error is in the Output panel
    }

    /// <summary>
    /// Unloads the current area (remembering its ground items when <paramref name="keepCurrentState"/>) and builds
    /// <paramref name="areaId"/>. The player arrives at exit <paramref name="entrance"/> if given, else at
    /// <paramref name="position"/> if the feet fit there, else at the map's start. Returns false (and changes
    /// nothing) if the area or its map can't be loaded.
    /// </summary>
    public bool EnterArea(string areaId, string? entrance, Vector2? position, bool keepCurrentState)
    {
        AreaData? area = World?.Find(areaId);
        if (area == null)
        {
            GD.PushError($"LevelBuilder: no area '{areaId}' in the WorldData.");
            return false;
        }
        MapData? map = LoadMap(area.MapPath);
        if (map == null) return false;

        Vector2? arrival = position;
        if (entrance != null)
        {
            AreaExitDef? e = area.ToCore().ExitByName(entrance);
            if (e != null && AreaTransitions.ArrivalCell(map, e.Marker) is { } cell)
                arrival = ToGodot(MapData.CellToWorld(cell.X, cell.Y));
            else
                GD.PushWarning($"LevelBuilder: area '{areaId}' has no usable entrance '{entrance}'; using the map start.");
        }

        if (keepCurrentState) RememberGroundItems();
        Unload();

        CurrentArea = area;
        State.CurrentArea = area.Id;
        AreaState st = State.Area(area.Id);
        bool firstVisit = !st.Visited;
        st.Visited = true;
        Build(map, st.DefeatedSpawns, firstVisit ? null : st.GroundItems, arrival);
        _exitTrigger.Reset();
        GD.Print($"LevelBuilder: entered area '{area.Id}'" + (entrance != null ? $" through '{entrance}'." : "."));
        if (!string.IsNullOrEmpty(area.DisplayName)) Hud.Message(area.DisplayName);
        AreaEntered?.Invoke(area.Id);
        return true;
    }

    /// <summary>Copies the current area's ground items into <see cref="State"/> (call before saving or leaving).</summary>
    public void RememberGroundItems()
    {
        if (CurrentArea == null) return;
        var items = new List<GroundItem>();
        foreach (Node n in GetChildren())
            if (n is ItemPickup { Item: { } item } p && !p.IsQueuedForDeletion())
                items.Add(new GroundItem(item.Id, p.Count, p.Position.X, p.Position.Y));
        State.Area(CurrentArea.Id).SetGroundItems(items);
    }

    /// <summary>Replaces the run state with a loaded one and builds <paramref name="areaId"/> with the player at
    /// <paramref name="position"/> (or the map start if it doesn't fit). Used by <see cref="SaveGame"/>.</summary>
    public bool LoadWorld(WorldState state, string areaId, Vector2? position)
    {
        WorldState old = State;
        State = state;
        if (EnterArea(areaId, entrance: null, position, keepCurrentState: false)) return true;
        State = old;
        return false;
    }

    private static MapData? LoadMap(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushError($"LevelBuilder: cannot open map '{path}' ({FileAccess.GetOpenError()}).");
            return null;
        }
        try
        {
            return MapData.Parse(file.GetAsText());
        }
        catch (FormatException ex)
        {
            GD.PushError($"LevelBuilder: bad map '{path}': {ex.Message}");
            return null;
        }
    }

    private void Build(MapData map, IReadOnlyCollection<string>? defeated, IReadOnlyList<GroundItem>? ground, Vector2? playerAt)
    {
        Map = map;
        BuildTiles(map);
        SpawnProps(map);
        SpawnObjects(map);
        SpawnEdge(map);
        PlacePlayer(map, playerAt);
        SpawnEnemies(map, defeated);
        SpawnGroundItems(ground);
        BakeNavigation(map);
        SetCameraLimits(map);
    }

    /// <summary>Frees everything the current area spawned (props, objects, edge, enemies, ground items) and its tiles.</summary>
    private void Unload()
    {
        foreach (Node n in GetChildren())
        {
            if (!n.IsInGroup(AreaGroup) && n is not ItemPickup) continue;
            RemoveChild(n); // out of the groups and the physics space now, not at the end of the frame
            n.QueueFree();
        }
        Floor?.Clear();
        Walls?.Clear();
        Map = null;
    }

    /// <summary>Adds a node spawned for the current area as a direct child of the y-sorted level.</summary>
    private void AddAreaChild(Node node)
    {
        node.AddToGroup(AreaGroup);
        AddChild(node);
    }

    /// <summary>
    /// Invisible walls along the outside of the grid, so open edges (exits) can't be walked or knocked off into the
    /// void. The player reaches an exit marker before this edge.
    /// </summary>
    private void SpawnEdge(MapData map)
    {
        Vector2[] o = ToGodot(map.GridOutline());
        var body = new StaticBody2D { Name = "AreaEdge", CollisionLayer = CollisionLayers.World, CollisionMask = 0 };
        for (int i = 0; i < o.Length; i++)
            body.AddChild(new CollisionShape2D { Shape = new SegmentShape2D { A = o[i], B = o[(i + 1) % o.Length] } });
        AddAreaChild(body);
    }

    private void SpawnGroundItems(IReadOnlyList<GroundItem>? ground)
    {
        if (ground == null || ground.Count == 0) return;
        PlayerInventory? inv = (Player as Player)?.Inventory;
        int spawned = 0;
        foreach (GroundItem g in ground)
        {
            if (inv?.Find(g.ItemId) is not { } item)
            {
                GD.PushWarning($"LevelBuilder: unknown item '{g.ItemId}' on the ground; dropped.");
                continue;
            }
            if (ItemPickup.Spawn(this, item, g.Count, new Vector2(g.X, g.Y)) != null) spawned++;
        }
        GD.Print($"LevelBuilder: restored {spawned} ground item(s).");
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
            AddAreaChild(node); // direct child of the y-sorted level so it sorts against walls and the player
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
            AddAreaChild(node);
        }
    }

    private void SpawnEnemies(MapData map, IReadOnlyCollection<string>? defeated)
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
        int count = 0;
        foreach (MapSpawn spawn in map.EnemySpawns)
        {
            string key = AreaTransitions.SpawnKey(spawn.X, spawn.Y);
            if (defeated != null && defeated.Contains(key)) continue; // stays dead (no respawn rule yet)
            if (EnemyScene.Instantiate() is not Enemy enemy) continue;
            enemy.Name = $"Enemy_{spawn.X}_{spawn.Y}";
            enemy.Position = ToGodot(MapData.CellToWorld(spawn.X, spawn.Y));
            enemy.Map = map;
            if (EnemyOverride != null) enemy.Data = EnemyOverride;
            string? areaId = CurrentArea?.Id;
            if (areaId != null) enemy.Defeated += () => State.Area(areaId).MarkDefeated(key);
            AddAreaChild(enemy); // direct child of the y-sorted level, like the pillars and the player
            count++;
        }
        GD.Print($"LevelBuilder: spawned {count} of {map.EnemySpawns.Count} enemies.");
    }

    private void PlacePlayer(MapData map, Vector2? wanted)
    {
        if (Player is Player p)
        {
            p.Map = map; // for the stuck-in-a-gap safety net
            p.Velocity = Vector2.Zero;
        }
        if (Player == null) return;
        System.Numerics.Vector2? w = wanted is { } v ? new System.Numerics.Vector2(v.X, v.Y) : null;
        Player.Position = ToGodot(AreaTransitions.SafePosition(map, w));
        Player.ResetPhysicsInterpolation();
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
        if (Camera is CameraRig rig) rig.Snap();
        else Camera.ResetSmoothing();
    }

    private static Vector2 ToGodot(System.Numerics.Vector2 v) => new(v.X, v.Y);

    private static Vector2[] ToGodot(System.Numerics.Vector2[] pts)
    {
        var result = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++) result[i] = ToGodot(pts[i]);
        return result;
    }
}
