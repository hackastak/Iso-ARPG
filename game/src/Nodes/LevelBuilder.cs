using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Audio;
using Game.Core.Camp;
using Game.Core.Events;
using Game.Core.Tiles;
using Game.Core.World;
using Game.Data;
using Game.Nodes.Audio;
using Game.Nodes.Camp;
using Game.Nodes.Enemies;
using Game.Nodes.Items;
using Game.Nodes.Chests;
using Game.Nodes.Npcs;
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
/// Builds the world at runtime from plain-text maps (<see cref="MapData"/>) and is the area loader.
/// <para>
/// The current area (the one under the player's feet) and its <b>seamless</b> neighbours are loaded together on one
/// iso grid (<see cref="WorldLayout"/>): one combined <see cref="Map"/> for tiles, collision, navigation, line of sight
/// and the gap safety net, with each area's props, buildings, enemies and ground items as direct children of this
/// y-sorted node. Walking across a join just changes the current area; neighbours that are no longer next to it are
/// unloaded (their ground items saved to <see cref="State"/> first) and new neighbours are built, with no pop and no
/// camera snap. A <b>swap</b> exit (non-seamless) unloads everything and builds the target area with the player at the
/// matching entrance, behind a short fade. Building doors are swap exits used with Interact (E) on the cell in front of
/// the door; interiors are ordinary areas with room walls ('|') and their own prop set and wall finish. Travel routes
/// (boats between docks, <see cref="TravelRouteData"/>) are E on a stop marker: a longer fade with a "Sailing to ..."
/// card that hides the swap. Water ('~') is blocked by a collision body and dock decks ('+') get deck sprites. The
/// player, HUD and run state are kept throughout. All the map/world logic lives in Game.Core;
/// this node only talks to the engine.
/// </para>
/// </summary>
public partial class LevelBuilder : Node2D
{
    /// <summary>Group of every node spawned for an area (each is also in that area's own group, <see cref="GroupOf"/>).</summary>
    public const string AreaGroup = "area_content";

    /// <summary>The areas and where a new game starts (resources/world/world.tres). Empty: <see cref="MapPath"/> is built as a one-area world.</summary>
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

    /// <summary>Dock deck sprites for '+' cells (resources/harbor/dock_deck.tres). Empty: decks are walkable but not drawn.</summary>
    [Export] public DeckFinishData? Decks { get; set; }

    /// <summary>Fallback scene for a prop letter that has no entry in <see cref="Props"/> (the old grey pillar).</summary>
    [Export] public PackedScene? PillarScene { get; set; }

    /// <summary>Scene instanced for each 'e' in the map (scenes/enemies/Enemy.tscn).</summary>
    [Export] public PackedScene? EnemyScene { get; set; }
    /// <summary>Scene instanced for each NPC an area lists (scenes/npcs/Npc.tscn).</summary>
    [Export] public PackedScene? NpcScene { get; set; }
    /// <summary>Scene instanced for each chest an area lists (scenes/chests/Chest.tscn).</summary>
    [Export] public PackedScene? ChestScene { get; set; }

    /// <summary>Optional: overrides the EnemyData of every spawned enemy (leave empty to use the scene's own).</summary>
    [Export] public EnemyData? EnemyOverride { get; set; }

    /// <summary>
    /// Navigation agent radius in pixels. The player's feet are a 9 px wide (4.5 px tall) ellipse; 10 px is
    /// slightly conservative so paths never graze walls. (2D nav is not iso-aware, so this is a circle in screen space.)
    /// </summary>
    [Export(PropertyHint.Range, "0,64,0.5")] public float AgentRadius { get; set; } = 10f;

    /// <summary>Extra pixels around the map that the camera may show.</summary>
    [Export(PropertyHint.Range, "0,512,1")] public int CameraMargin { get; set; } = 96;

    /// <summary>Seconds of the fade to black (and, a bit longer, back) on a swap exit or a door. Seamless joins never fade.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float FadeTime { get; set; } = 0.18f;

    // Placeholder tile atlas coordinates; see resources/tilesets/iso_placeholder.tres.
    private const int PlaceholderFloorSource = 0;
    private const int PlaceholderFloorVariants = 4;
    private const int PlaceholderWallSource = 1;

    /// <summary>The combined map of the loaded areas, in world cells (null before the first build).</summary>
    public MapData? Map { get; private set; }

    /// <summary>The area under the player's feet (on a shared join cell: the one they came from).</summary>
    public AreaData? CurrentArea { get; private set; }

    /// <summary>Where every area sits on the world grid (null if there is no world at all).</summary>
    public WorldLayout? Layout { get; private set; }

    /// <summary>Ids of the loaded areas: the current one and its seamless neighbours.</summary>
    public IReadOnlyList<string> LoadedAreas => _loaded;

    /// <summary>Run state of every area. Replaced by <see cref="LoadWorld"/>; a fresh scene (R restart) starts empty.</summary>
    public WorldState State { get; private set; } = new();

    /// <summary>True during a swap, a door or a trip (input is locked; saving waits until it's over).</summary>
    public bool IsTravelling => _travelling;

    /// <summary>True if the player stands on a door or travel stop, i.e. E would use it (NPCs yield to it; see Game.Core.Interaction.InteractPriority).</summary>
    public bool HasInteractTarget => !_travelling && (DoorHere() != null || StopHere() != null);

    /// <summary>z_index of dock decks: above the floor layer (-10), below shadows (-5) and everything standing.</summary>
    public const int DeckZ = -7;
    /// <summary>Land floor tiles drawn over deck posts where a pier meets the shore: above the decks, under shadows.</summary>
    public const int LandCoverZ = -6;

    /// <summary>Raised when the current area changes (argument: its id), by walking across a join or by a swap/load.</summary>
    public event Action<string>? AreaEntered;

    private List<string> _loaded = new();
    private readonly ExitTrigger _exitTrigger = new();
    private bool _travelling;
    private bool _refreshPending;
    private StaticBody2D? _edge;
    private ColorRect? _fade;
    private Tween? _fadeTween;
    private Node2D? _prompt;
    private Label? _promptLabel;
    private Label? _card;
    private List<TravelRouteDef> _routes = new();
    private List<Vector2>? _interactCells;

    public static string GroupOf(string areaId) => "area:" + areaId;

    public override void _Ready()
    {
        BuildOverlays();
        if (World == null)
        {
            // No world: the single map at MapPath is a one-area world.
            var only = new AreaData { Id = "map", DisplayName = "", MapPath = MapPath };
            World = new WorldData { StartArea = only.Id };
            World.Areas.Add(only);
        }
        Layout = BuildLayout(World);
        _routes = World.ToCore().Routes.ToList();
        AudioDirector.EnsureExists(this);
        AudioDirector.SetWorld(World); // before the first area: its music starts with the EnteredArea event
        if (Layout == null || !EnterArea(World.StartArea, entrance: null, localPosition: null, keepCurrentState: false))
            GD.PushError($"LevelBuilder: cannot build the start area '{World.StartArea}'.");
        ValidatePlacements();
    }

    private void ValidatePlacements()
    {
        if (World == null || Layout == null) return;
        var chests = new List<ChestDef>();
        var chestPlaces = new Dictionary<string, IReadOnlyList<ChestPlacement>>();
        var npcPlaces = new Dictionary<string, IReadOnlyList<NpcPlacementRef>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (AreaData? area in World.Areas)
        {
            if (area == null) continue;
            var clist = new List<ChestPlacement>();
            foreach (ChestPlacementData? p in area.Chests)
            {
                if (p?.Chest == null) continue;
                if (seen.Add(p.Chest.Id)) chests.Add(p.Chest.ToCore());
                clist.Add(p.ToCore());
            }
            chestPlaces[area.Id] = clist;
            npcPlaces[area.Id] = area.Npcs.Where(n => n != null).Select(n => new NpcPlacementRef(n!.CellX, n.CellY)).ToList();
        }
        WorldLayout layout = Layout;
        MapData? MapOf(string id) => layout.Contains(id) ? layout.MapOf(id) : null;
        foreach (string e in ChestValidation.Validate(chests, chestPlaces, itemExists: null, MapOf, npcPlaces))
            GD.PushError($"LevelBuilder: {e}");
    }

    private static WorldLayout? BuildLayout(WorldData world)
    {
        var maps = new Dictionary<string, MapData>();
        foreach (AreaData a in world.Areas)
            if (a != null && !string.IsNullOrEmpty(a.Id) && LoadMap(a.MapPath) is { } m) maps[a.Id] = m;
        if (maps.Count == 0) return null;
        WorldDef def = world.ToCore();
        var problems = WorldDef.Validate(def.StartArea, def.Areas.ToList(), a => maps.GetValueOrDefault(a.Id), def.Routes);
        WorldLayout layout = WorldLayout.Build(def, maps, out List<string> layoutErrors);
        problems.AddRange(layoutErrors);
        foreach (string p in problems) GD.PushError($"LevelBuilder: world data: {p}");
        return layout;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Layout == null || Map == null || CurrentArea == null || World == null || _travelling) return;
        if (Player == null || Player is Player { IsDead: true }) return;
        var feet = new System.Numerics.Vector2(Player.Position.X, Player.Position.Y);

        // Walking across a seamless join: the area under the feet becomes current once the player is off the
        // shared cells (the current area wins there), and the loaded set follows.
        string? here = Layout.AreaAt(feet, _loaded, CurrentArea.Id);
        if (here != null && here != CurrentArea.Id) SetCurrent(here);

        char? onMarker = Map.ExitAt(feet);
        string areaId = here ?? CurrentArea.Id;
        UpdatePrompt(areaId, onMarker);

        char? fired = _exitTrigger.Update(onMarker);
        if (fired is not { } marker) return;
        AreaExitDef? exit = World.Find(areaId)?.ToCore().ExitByMarker(marker);
        if (exit == null)
        {
            if (TravelRoutes.RouteAt(_routes, areaId, marker) != null) return; // a stop: waits for E
            GD.PushWarning($"LevelBuilder: exit marker '{marker}' in area '{areaId}' has no exit in its AreaData.");
            return;
        }
        if (exit.Seamless || exit.Use != ExitUse.Walk) return; // joins are walked across; doors wait for E
        BeginTravel(exit);
    }

    /// <summary>
    /// Interact (E) on a door marker goes through the door; on a travel stop it starts the trip. Pickups win: if E
    /// would take an item (the inventory handles E too, in either order), the door or stop waits for the next press.
    /// </summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputSetup.Interact)) return;
        if (TryUseHere(yieldToPickups: true)) GetViewport().SetInputAsHandled();
    }

    /// <summary>
    /// Uses the door or travel stop the player is standing on, like E there (a click that walked onto it calls this).
    /// <paramref name="yieldToPickups"/>: with an item in reach, E takes the item first, so the door waits; a click that
    /// asked for the door passes false. True if a door or trip started.
    /// </summary>
    public bool TryUseHere(bool yieldToPickups)
    {
        if (_travelling) return false;
        AreaExitDef? door = DoorHere();
        (string Area, char Marker)? stop = door == null ? StopHere() : null;
        if (door == null && stop == null) return false;
        if (yieldToPickups && Player is Player { Inventory: { HasPickupInReach: true } }) return false;
        if (door != null) BeginTravel(door);
        else if (stop is { } s) BeginTrip(s.Area, s.Marker);
        return true;
    }

    /// <summary>
    /// The doors and travel stops of the loaded areas, as the pixel centre of each of their cells: what a click can walk
    /// to and use with <see cref="TryUseHere"/>. Walk-through exits and area joins are not listed (you just walk).
    /// </summary>
    public IReadOnlyList<Vector2> InteractCells()
    {
        if (_interactCells != null) return _interactCells;
        var cells = new List<Vector2>();
        if (Map != null && Layout != null && CurrentArea != null)
        {
            foreach (char marker in Map.ExitMarkers)
                foreach ((int x, int y) in Map.ExitCells(marker))
                {
                    System.Numerics.Vector2 at = MapData.CellToWorld(x, y);
                    if (DoorAt(at) != null || StopAt(at) != null) cells.Add(ToGodot(at));
                }
        }
        _interactCells = cells;
        return cells;
    }

    /// <summary>The travel stop (area, marker) the player is standing on, if any.</summary>
    private (string Area, char Marker)? StopHere()
    {
        if (Player == null || Player is Player { IsDead: true }) return null;
        return StopAt(new System.Numerics.Vector2(Player.Position.X, Player.Position.Y));
    }

    /// <summary>The travel stop (area, marker) at a world position (the player's feet, or a cell centre), if any.</summary>
    private (string Area, char Marker)? StopAt(System.Numerics.Vector2 feet)
    {
        if (Map == null || CurrentArea == null || Layout == null || _routes.Count == 0) return null;
        if (Map.ExitAt(feet) is not { } marker) return null;
        string areaId = Layout.AreaAt(feet, _loaded, CurrentArea.Id) ?? CurrentArea.Id;
        if (World?.Find(areaId)?.ToCore().ExitByMarker(marker) != null) return null; // an exit, not a stop
        return TravelRoutes.RouteAt(_routes, areaId, marker) != null ? (areaId, marker) : null;
    }

    /// <summary>
    /// A trip along a travel route: fade to black, the "Sailing to ..." card (the area swap happens behind it), fade
    /// back in, all within the route's travel time. Input is locked meanwhile; the trip lands like any swap (run state
    /// kept, so it saves and loads like any area change).
    /// </summary>
    private void BeginTrip(string fromArea, char marker)
    {
        if (Layout == null) return;
        WorldLayout layout = Layout;
        var trip = TravelRoutes.Resolve(_routes, id => layout.Contains(id) ? layout.MapOf(id) : null, fromArea, marker);
        if (trip is not { } t)
        {
            GD.PushWarning($"LevelBuilder: travel stop '{marker}' in '{fromArea}' leads nowhere usable (see the world data errors).");
            Hud.Message("The way is blocked");
            return;
        }
        string destination = NameOf(t.To.Area);
        Vector2 arrival = ToGodot(MapData.CellToWorld(t.Arrival.X, t.Arrival.Y)); // the stop's cell, area-local pixels
        GD.Print($"LevelBuilder: {t.Route.Vehicle} '{t.Route.Id}' from {fromArea}/{marker} to {t.To}.");
        TravelRouteData? routeData = World?.Routes.FirstOrDefault(r => r?.Id == t.Route.Id);
        AudioDirector.Play(routeData?.DepartCue ?? "");
        _travelling = true;
        HidePrompt();
        if (Player is Player p) p.InputLocked = true;
        _fadeTween?.Kill();
        if (_fade == null || _card == null)
        {
            Callable.From(() => { Trip(t.To.Area, arrival); EndTravel(); }).CallDeferred();
            return;
        }
        (float fadeOut, float hold, float fadeIn) = TravelRoutes.Timing(t.Route);
        float cardFade = Mathf.Min(0.15f, hold / 4f);
        _card.Text = TravelRoutes.CardText(t.Route.Vehicle, destination);
        _card.Modulate = new Color(1, 1, 1, 0);
        _card.Visible = true;
        _fadeTween = CreateTween().SetIgnoreTimeScale(true);
        _fadeTween.TweenProperty(_fade, "color:a", 1f, fadeOut);
        _fadeTween.TweenCallback(Callable.From(() => Trip(t.To.Area, arrival))); // behind black: the load can hitch
        _fadeTween.TweenProperty(_card, "modulate:a", 1f, cardFade);
        _fadeTween.TweenInterval(Mathf.Max(0f, hold - 2f * cardFade));
        _fadeTween.TweenProperty(_card, "modulate:a", 0f, cardFade);
        _fadeTween.TweenCallback(Callable.From(() => AudioDirector.Play(routeData?.ArriveCue ?? "")));
        _fadeTween.TweenProperty(_fade, "color:a", 0f, fadeIn);
        _fadeTween.TweenCallback(Callable.From(() =>
        {
            HideCard();
            EndTravel();
            Hud.Message(destination); // the one EnterArea showed was under the card
        }));
    }

    private void Trip(string areaId, Vector2 arrival)
    {
        if (!EnterArea(areaId, entrance: null, localPosition: arrival, keepCurrentState: true))
            Hud.Message("The way is blocked"); // bad data; the error is in the Output panel
    }

    private void HideCard()
    {
        if (_card == null) return;
        _card.Visible = false;
        _card.Modulate = new Color(1, 1, 1, 0);
    }

    private string NameOf(string areaId) => World?.Find(areaId)?.DisplayName is { Length: > 0 } d ? d : areaId;

    /// <summary>The door (Interact exit) the player is standing on, if any.</summary>
    private AreaExitDef? DoorHere()
    {
        if (Player == null || Player is Player { IsDead: true }) return null;
        return DoorAt(new System.Numerics.Vector2(Player.Position.X, Player.Position.Y));
    }

    /// <summary>The door (Interact exit) at a world position (the player's feet, or a cell centre), if any.</summary>
    private AreaExitDef? DoorAt(System.Numerics.Vector2 feet)
    {
        if (Map == null || CurrentArea == null || World == null || Layout == null) return null;
        if (Map.ExitAt(feet) is not { } marker) return null;
        string areaId = Layout.AreaAt(feet, _loaded, CurrentArea.Id) ?? CurrentArea.Id;
        AreaExitDef? exit = World.Find(areaId)?.ToCore().ExitByMarker(marker);
        return exit is { Use: ExitUse.Interact, Seamless: false } ? exit : null;
    }

    /// <summary>Fade out, swap areas (deferred: never free bodies mid physics step), fade in. Input is locked meanwhile.</summary>
    private void BeginTravel(AreaExitDef exit)
    {
        if (exit.Use == ExitUse.Interact) AudioDirector.Play(CueIds.DoorOpen);
        _travelling = true;
        HidePrompt();
        if (Player is Player p) p.InputLocked = true;
        _fadeTween?.Kill();
        if (_fade == null || FadeTime <= 0f)
        {
            Callable.From(() => { Travel(exit); EndTravel(); }).CallDeferred();
            return;
        }
        _fadeTween = CreateTween().SetIgnoreTimeScale(true);
        _fadeTween.TweenProperty(_fade, "color:a", 1f, FadeTime);
        _fadeTween.TweenCallback(Callable.From(() => Travel(exit)));
        _fadeTween.TweenProperty(_fade, "color:a", 0f, FadeTime * 1.3f);
        _fadeTween.TweenCallback(Callable.From(EndTravel));
    }

    private void EndTravel()
    {
        _travelling = false;
        if (Player is Player p) p.InputLocked = false;
    }

    /// <summary>Stops a fade in progress (a load replaces the travel) and clears the screen.</summary>
    private void CancelTravel()
    {
        _fadeTween?.Kill();
        _fadeTween = null;
        if (_fade != null) _fade.Color = new Color(0, 0, 0, 0);
        HideCard();
        EndTravel();
    }

    private void Travel(AreaExitDef exit)
    {
        if (!EnterArea(exit.TargetArea, exit.TargetExit, localPosition: null, keepCurrentState: true))
            Hud.Message("The way is blocked"); // bad data; the error is in the Output panel
        else if (exit.Use == ExitUse.Interact) AudioDirector.Play(CueIds.DoorClose);
    }

    /// <summary>The black full-screen fade, the travel card over it, and the "[E] ..." prompt shown over doors and stops.</summary>
    private void BuildOverlays()
    {
        var layer = new CanvasLayer { Name = "FadeLayer", Layer = 100 };
        _fade = new ColorRect { Name = "Fade", Color = new Color(0, 0, 0, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        _fade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_fade);
        _card = new Label
        {
            Name = "TravelCard",
            Visible = false,
            Modulate = new Color(1, 1, 1, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { FontSize = 30, OutlineSize = 6, OutlineColor = new Color(0, 0, 0, 0.9f) },
        };
        _card.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_card);
        AddChild(layer);

        _prompt = new Node2D { Name = "DoorPrompt", ZIndex = 100, Visible = false };
        _promptLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector2(-100, -84),
            Size = new Vector2(200, 24),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { FontSize = 14, OutlineSize = 4, OutlineColor = new Color(0, 0, 0, 0.85f) },
        };
        _prompt.AddChild(_promptLabel);
        AddChild(_prompt);
    }

    private void UpdatePrompt(string areaId, char? marker)
    {
        if (_prompt == null || _promptLabel == null || Map == null || Layout == null || World == null) return;
        string? text = null;
        if (marker is { } m)
        {
            AreaExitDef? exit = World.Find(areaId)?.ToCore().ExitByMarker(m);
            if (exit is { Use: ExitUse.Interact, Seamless: false })
                text = $"[E] Enter {NameOf(exit.TargetArea)}";
            else if (exit == null && TravelRoutes.RouteAt(_routes, areaId, m) is { } route && route.Destination(areaId, m) is { } to)
                text = TravelRoutes.PromptText(route.Vehicle, NameOf(to.Area));
        }
        if (text == null || marker is not { } at)
        {
            HidePrompt();
            return;
        }
        _promptLabel.Text = text;
        // Over the marker's middle cell, so it doesn't follow the player around.
        IReadOnlyList<(int X, int Y)> cells = Layout.MapOf(areaId).ExitCells(at);
        (int ox, int oy) = Layout.Offset(areaId);
        (int cx, int cy) = cells[(cells.Count - 1) / 2];
        _prompt.Position = ToGodot(MapData.CellToWorld(cx + ox, cy + oy));
        _prompt.Visible = true;
    }

    private void HidePrompt()
    {
        if (_prompt != null) _prompt.Visible = false;
    }

    /// <summary>The current area changed by walking: announce it and (deferred) load/unload neighbours.</summary>
    private void SetCurrent(string areaId)
    {
        AreaData? area = World?.Find(areaId);
        if (area == null || Layout == null) return;
        CurrentArea = area;
        State.CurrentArea = areaId;
        GD.Print($"LevelBuilder: walked into area '{areaId}'.");
        if (!string.IsNullOrEmpty(area.DisplayName)) Hud.Message(area.DisplayName);
        AreaEntered?.Invoke(areaId);
        GameEvents.Publish(new EnteredArea(areaId));
        if (SameSet(Layout.LoadSet(areaId), _loaded) || _refreshPending) return;
        _refreshPending = true;
        Callable.From(() =>
        {
            _refreshPending = false;
            if (CurrentArea != null && Layout != null) SetLoaded(Layout.LoadSet(CurrentArea.Id));
        }).CallDeferred();
    }

    private static bool SameSet(IReadOnlyList<string> a, IReadOnlyList<string> b) => a.Count == b.Count && a.All(b.Contains);

    /// <summary>
    /// Hard swap or (re)load: frees every loaded area (remembering their ground items when
    /// <paramref name="keepCurrentState"/>) and builds <paramref name="areaId"/> plus its seamless neighbours. The
    /// player arrives at exit <paramref name="entrance"/> if given, else at <paramref name="localPosition"/> (pixels in
    /// the area's own coordinates, as saves store it) if the feet fit there, else at the area's start. Returns false
    /// (and changes nothing) if the area isn't in the world.
    /// </summary>
    public bool EnterArea(string areaId, string? entrance, Vector2? localPosition, bool keepCurrentState)
    {
        AreaData? area = World?.Find(areaId);
        if (area == null || Layout == null || !Layout.Contains(areaId))
        {
            GD.PushError($"LevelBuilder: no loadable area '{areaId}' in the WorldData.");
            return false;
        }
        MapData own = Layout.MapOf(areaId);

        Vector2? arrival = localPosition;
        if (entrance != null)
        {
            AreaExitDef? e = area.ToCore().ExitByName(entrance);
            if (e != null && AreaTransitions.ArrivalCell(own, e.Marker, e.Use) is { } cell)
                arrival = ToGodot(MapData.CellToWorld(cell.X, cell.Y));
            else
                GD.PushWarning($"LevelBuilder: area '{areaId}' has no usable entrance '{entrance}'; using its start.");
        }

        if (keepCurrentState) RememberGroundItems();
        UnloadAll();

        CurrentArea = area;
        State.CurrentArea = area.Id;
        SetLoaded(Layout.LoadSet(area.Id));
        PlacePlayer(area.Id, arrival);
        if (Camera is CameraRig rig) rig.Snap();
        else Camera?.ResetSmoothing();
        _exitTrigger.Reset();
        GD.Print($"LevelBuilder: entered area '{area.Id}'" + (entrance != null ? $" through '{entrance}'." : "."));
        if (!string.IsNullOrEmpty(area.DisplayName)) Hud.Message(area.DisplayName);
        AreaEntered?.Invoke(area.Id);
        GameEvents.Publish(new EnteredArea(area.Id));
        return true;
    }

    /// <summary>Replaces the run state with a loaded one and builds <paramref name="areaId"/> with the player at
    /// <paramref name="localPosition"/> (area pixels; the area's start if it doesn't fit). Used by <see cref="SaveGame"/>.</summary>
    public bool LoadWorld(WorldState state, string areaId, Vector2? localPosition)
    {
        CancelTravel();
        WorldState old = State;
        State = state;
        if (EnterArea(areaId, entrance: null, localPosition, keepCurrentState: false)) return true;
        State = old;
        return false;
    }

    /// <summary>A world position in <paramref name="areaId"/>'s own pixel coordinates (what saves store).</summary>
    public Vector2 ToAreaLocal(string areaId, Vector2 world)
        => Layout == null ? world : ToGodot(Layout.ToLocal(areaId, ToNum(world)));

    /// <summary>Copies every loaded area's ground items into <see cref="State"/> (call before saving or a swap).</summary>
    public void RememberGroundItems()
    {
        foreach (string id in _loaded) PersistArea(id);
    }

    /// <summary>The loaded area a ground position belongs to (join cells: the first area in world order).</summary>
    private string? OwnerAt(Vector2 world) => Layout?.AreaAt(ToNum(world), _loaded) ?? CurrentArea?.Id;

    private void PersistArea(string areaId)
    {
        if (Layout == null) return;
        var items = new List<GroundItem>();
        foreach (Node n in GetChildren())
        {
            if (n is not ItemPickup { Item: { } item } p || p.IsQueuedForDeletion() || OwnerAt(p.Position) != areaId) continue;
            Vector2 local = ToAreaLocal(areaId, p.Position);
            items.Add(new GroundItem(item.Id, p.Count, local.X, local.Y, p.Roll));
        }
        State.Area(areaId).SetGroundItems(items);
    }

    /// <summary>
    /// Makes <paramref name="want"/> the loaded set: saves and frees areas that drop out, recomposes the combined map,
    /// repaints only changed tiles, spawns new areas' content, and rebuilds the world edge, navigation and camera limits.
    /// </summary>
    private void SetLoaded(IReadOnlyList<string> want)
    {
        if (Layout == null) return;
        List<string> removed = _loaded.Where(id => !want.Contains(id)).ToList();
        List<string> added = want.Where(id => !_loaded.Contains(id)).ToList();
        foreach (string id in removed)
        {
            PersistArea(id);
            FreeArea(id);
        }
        _loaded = want.ToList();
        Map = Layout.Compose(_loaded);
        _interactCells = null;

        PaintTiles(Map);
        if (Player is Player p) p.Map = Map; // for the stuck-in-a-gap safety net
        foreach (Node n in GetChildren())
            if (n is Enemy e) e.Map = Map; // line of sight across joins
        foreach (string id in added) SpawnArea(id);
        BuildEdge(Map);
        BakeNavigation(Map);
        SetCameraLimits();
        if (removed.Count + added.Count > 0)
            GD.Print($"LevelBuilder: loaded [{string.Join(", ", _loaded)}]" +
                     (added.Count > 0 ? $", +{string.Join(", ", added)}" : "") + (removed.Count > 0 ? $", -{string.Join(", ", removed)}" : "") + ".");
    }

    private void SpawnArea(string areaId)
    {
        if (Layout == null) return;
        AreaState st = State.Area(areaId);
        bool firstVisit = !st.Visited;
        st.Visited = true; // from now on its ground items are tracked
        MapData m = Layout.MapOf(areaId);
        (int ox, int oy) = Layout.Offset(areaId);
        string group = GroupOf(areaId);
        AreaData? area = World?.Find(areaId);
        PropSetData? props = area?.Props ?? Props; // interiors bring their own furniture set
        SpawnProps(m, ox, oy, group, props);
        SpawnObjects(m, ox, oy, group, props);
        SpawnRoomWalls(m, ox, oy, group, area?.Walls);
        SpawnWater(m, ox, oy, group);
        SpawnDecks(m, ox, oy, group);
        SpawnEnemies(areaId, m, ox, oy, group, st.DefeatedSpawns);
        SpawnNpcs(areaId, area, ox, oy, group);
        SpawnChests(areaId, area, ox, oy, group);
        SpawnCamps(areaId, group);
        if (!firstVisit) SpawnGroundItems(areaId, st.GroundItems);
    }

    /// <summary>Frees one area's spawned nodes and the ground items lying in it.</summary>
    private void FreeArea(string areaId)
    {
        foreach (Node n in GetChildren())
        {
            bool mine = n.IsInGroup(GroupOf(areaId)) || (n is ItemPickup p && OwnerAt(p.Position) == areaId);
            if (!mine) continue;
            RemoveChild(n); // out of the groups and the physics space now, not at the end of the frame
            n.QueueFree();
        }
    }

    /// <summary>Frees everything every area spawned, and the tiles (before a swap or a load).</summary>
    private void UnloadAll()
    {
        foreach (Node n in GetChildren())
        {
            if (!n.IsInGroup(AreaGroup) && n is not ItemPickup) continue;
            RemoveChild(n);
            n.QueueFree();
        }
        _loaded = new List<string>();
        Floor?.Clear();
        Walls?.Clear();
        Map = null;
        _interactCells = null;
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

    /// <summary>Adds a node spawned for an area as a direct child of the y-sorted level.</summary>
    private void AddAreaChild(Node node, string group)
    {
        node.AddToGroup(AreaGroup);
        node.AddToGroup(group);
        AddChild(node);
    }

    /// <summary>
    /// Invisible walls along every side of a floor cell that faces void: the true edges of the loaded world, e.g.
    /// beyond a swap exit in a map's border. Joins between loaded areas are not void, so they get none.
    /// </summary>
    private void BuildEdge(MapData map)
    {
        if (_edge == null || !IsInstanceValid(_edge))
        {
            _edge = new StaticBody2D { Name = "WorldEdge", CollisionLayer = CollisionLayers.World, CollisionMask = 0 };
            AddChild(_edge);
        }
        foreach (Node c in _edge.GetChildren())
        {
            _edge.RemoveChild(c);
            c.QueueFree();
        }
        foreach ((System.Numerics.Vector2 a, System.Numerics.Vector2 b) in map.VoidEdges())
            _edge.AddChild(new CollisionShape2D { Shape = new SegmentShape2D { A = ToGodot(a), B = ToGodot(b) } });
    }

    /// <summary>
    /// Sets up a camp where <paramref name="world"/> is (the player's feet): records it in the run state (the oldest camp goes when
    /// there are more than <c>MaxCamps</c>, so by default the camp moves), frees every camp node and spawns the state's camps in the
    /// loaded areas. False if the position belongs to no loaded area.
    /// </summary>
    public bool PlaceCamp(Vector2 world, CampData data)
    {
        if (Layout == null || OwnerAt(world) is not { } areaId) return false;
        Vector2 local = ToAreaLocal(areaId, world);
        State.PlaceCamp(new CampSpot(areaId, local.X, local.Y), data.ToSettings().MaxCamps);
        foreach (Node n in GetChildren())
        {
            if (n is not CampSite) continue;
            RemoveChild(n);
            n.QueueFree();
        }
        foreach (string id in _loaded) SpawnCamps(id, GroupOf(id));
        return true;
    }

    /// <summary>Spawns the camps the player set up in an area (from the run state, so loads and area swaps bring them back).</summary>
    private void SpawnCamps(string areaId, string group)
    {
        if (Layout == null) return;
        CampData data = CampData.Shared ?? new CampData();
        CampSettings settings = data.ToSettings();
        foreach (CampSpot spot in State.CampsIn(areaId))
        {
            CampSite site = CampSite.Create(data, settings);
            site.Position = ToGodot(Layout.ToWorld(areaId, new System.Numerics.Vector2(spot.X, spot.Y)));
            AddAreaChild(site, group);
        }
    }

    private void SpawnGroundItems(string areaId, IReadOnlyList<GroundItem> ground)
    {
        if (ground.Count == 0 || Layout == null) return;
        PlayerInventory? inv = (Player as Player)?.Inventory;
        int spawned = 0;
        foreach (GroundItem g in ground)
        {
            if (inv?.Find(g.ItemId) is not { } item)
            {
                GD.PushWarning($"LevelBuilder: unknown item '{g.ItemId}' on the ground in '{areaId}'; dropped.");
                continue;
            }
            Vector2 world = ToGodot(Layout.ToWorld(areaId, new System.Numerics.Vector2(g.X, g.Y)));
            if (ItemPickup.Spawn(this, item, g.Count, world, item.ToDef().IsEquipment ? g.Roll : null) != null) spawned++;
        }
        GD.Print($"LevelBuilder: restored {spawned} ground item(s) in '{areaId}'.");
    }

    /// <summary>
    /// Paints the combined map, changing only cells whose tile differs, so loading a neighbour never flickers or
    /// rebuilds the collision of cells the player is standing next to.
    /// </summary>
    private void PaintTiles(MapData map)
    {
        var floors = new Dictionary<Vector2I, (int Source, Vector2I Atlas)>();
        var walls = new Dictionary<Vector2I, (int Source, Vector2I Atlas)>();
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
                        floors[cell] = (PlaceholderFloorSource, new Vector2I(MapData.FloorVariant(x, y, PlaceholderFloorVariants), 0));
                        break;
                    case CellKind.Wall:
                        walls[cell] = (PlaceholderWallSource, Vector2I.Zero);
                        break;
                }
                continue;
            }
            // Gridwright: a floor under every non-void cell (fences, hedges and props don't cover the whole diamond).
            if (GridwrightTiles.FloorAt(map, x, y) is { } f) floors[cell] = (f.Source, new Vector2I(f.AtlasX, f.AtlasY));
            if (GridwrightTiles.WallAt(map, x, y) is { } w) walls[cell] = (w.Source, new Vector2I(w.AtlasX, w.AtlasY));
        }
        int changed = Apply(Floor, floors) + Apply(Walls, walls);
        GD.Print($"LevelBuilder: painted tiles, {changed} cell(s) changed.");

        static int Apply(TileMapLayer? layer, Dictionary<Vector2I, (int Source, Vector2I Atlas)> want)
        {
            if (layer == null) return 0;
            int n = 0;
            foreach (Vector2I c in layer.GetUsedCells())
                if (!want.ContainsKey(c)) { layer.EraseCell(c); n++; }
            foreach ((Vector2I c, (int src, Vector2I atlas)) in want)
            {
                if (layer.GetCellSourceId(c) == src && layer.GetCellAtlasCoords(c) == atlas) continue;
                layer.SetCell(c, src, atlas);
                n++;
            }
            return n;
        }
    }

    private void SpawnProps(MapData map, int ox, int oy, string group, PropSetData? props)
    {
        Vector2[] footprint = ToGodot(MapData.PropFootprint(0, 0));
        foreach (MapProp prop in map.Props)
        {
            Node2D? node = null;
            if (props?.Find(prop.Kind) is { } data)
                node = PropInstance.Create(data, 1, 1, footprint);
            else if (PillarScene?.Instantiate() is Node2D pillar)
                node = pillar;
            if (node == null)
            {
                GD.PushWarning($"LevelBuilder: no PropData for map letter '{prop.Kind}' and no PillarScene.");
                continue;
            }
            int wx = prop.X + ox, wy = prop.Y + oy;
            node.Name = $"Prop_{prop.Kind}_{wx}_{wy}";
            node.Position = ToGodot(MapData.CellToWorld(wx, wy));
            AddAreaChild(node, group); // direct child of the y-sorted level so it sorts against walls and the player
        }
    }

    /// <summary>
    /// Large objects (upper-case letters): one node per rectangle, placed and Y-sorted at the middle of the footprint,
    /// blocking the whole footprint. Nav and line of sight already treat these cells as blocked (CellKind.Object).
    /// </summary>
    private void SpawnObjects(MapData map, int ox, int oy, string group, PropSetData? props)
    {
        foreach (MapObject local in map.Objects)
        {
            MapObject obj = local with { X = local.X + ox, Y = local.Y + oy };
            Vector2 center = ToGodot(MapData.ObjectCenter(obj));
            Vector2[] outline = ToGodot(MapData.ObjectFootprint(obj));
            for (int i = 0; i < outline.Length; i++) outline[i] -= center;

            PropData? data = props?.Find(obj.Kind);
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
            AddAreaChild(node, group);
        }
    }

    /// <summary>
    /// Room walls ('|'): one body blocking every room-wall cell (they have no tile, so no tile collision), and the
    /// wall finish's sprites on the room's edges (<see cref="InteriorWalls"/>), each Y-sorted with the level.
    /// </summary>
    private void SpawnRoomWalls(MapData map, int ox, int oy, string group, WallFinishData? finish)
    {
        StaticBody2D? body = null;
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
        {
            if (map.GlyphAt(x, y) != MapLegend.RoomWall) continue;
            if (body == null)
            {
                body = new StaticBody2D { Name = $"RoomWalls_{ox}_{oy}", CollisionLayer = CollisionLayers.World, CollisionMask = 0 };
                AddAreaChild(body, group);
            }
            body.AddChild(new CollisionPolygon2D { Polygon = ToGodot(MapData.CellDiamond(x + ox, y + oy)) });
        }
        if (body == null) return;
        AddAreaChild(BuildShadowMask(map, ox, oy), group);
        if (finish == null)
        {
            GD.PushWarning("LevelBuilder: map has room walls ('|') but its AreaData has no Walls finish; they only block.");
            return;
        }
        int count = 0;
        foreach (WallPieceAt local in InteriorWalls.Pieces(map))
        {
            if (finish.Get(local.Piece) is not { } tex) continue;
            WallPieceAt piece = local with { X = local.X + ox, Y = local.Y + oy };
            Vector2 at = ToGodot(InteriorWalls.SortPoint(piece));
            Vector2 back = ToGodot(InteriorWalls.BackCorner(piece.X, piece.Y));
            var node = new Node2D { Name = $"Wall_{piece.Piece}_{piece.X}_{piece.Y}", Position = at };
            node.AddChild(new Sprite2D
            {
                Texture = tex,
                Centered = false,
                Offset = back - finish.AnchorOf(piece.Piece) - at,
                TextureFilter = TextureFilterEnum.Nearest,
            });
            AddAreaChild(node, group);
            count++;
        }
        GD.Print($"LevelBuilder: placed {count} {finish.Style} wall piece(s).");
    }

    /// <summary>
    /// Water ('~'): one body blocking every water cell (its tile is a floor tile, with no collision). Navigation and
    /// line of sight already treat water as blocked (CellKind.Water).
    /// </summary>
    private void SpawnWater(MapData map, int ox, int oy, string group)
    {
        StaticBody2D? body = null;
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
        {
            if (!map.IsWater(x, y)) continue;
            if (body == null)
            {
                body = new StaticBody2D { Name = $"Water_{ox}_{oy}", CollisionLayer = CollisionLayers.World, CollisionMask = 0 };
                AddAreaChild(body, group);
            }
            body.AddChild(new CollisionPolygon2D { Polygon = ToGodot(MapData.CellDiamond(x + ox, y + oy)) });
        }
    }

    /// <summary>
    /// Dock decks: a deck sprite on every deck cell (<see cref="DockDecks"/>), drawn <see cref="DeckFinishData.Lift"/> px
    /// lower than the pack's (so the planks are at ground level and the posts reach into the water), at
    /// <see cref="DeckZ"/>: on the water tiles, under shadows and everything standing. The cells are plain walkable floor.
    /// Where a pier meets land, the land floor tile is drawn again at <see cref="LandCoverZ"/> on each neighbouring land
    /// cell so the posts are hidden by the ground.
    /// </summary>
    private void SpawnDecks(MapData map, int ox, int oy, string group)
    {
        List<DeckPieceAt> pieces = DockDecks.Pieces(map);
        if (pieces.Count == 0) return;
        if (Decks == null)
        {
            GD.PushWarning("LevelBuilder: map has dock decks ('+') but no Decks finish is set; they are walkable water.");
            return;
        }
        foreach (DeckPieceAt local in pieces)
        {
            if (Decks.Get(local.Piece) is not { } tex) continue;
            int wx = local.X + ox, wy = local.Y + oy;
            Vector2 at = ToGodot(MapData.CellToWorld(wx, wy));
            var node = new Node2D { Name = $"Deck_{local.Piece}_{wx}_{wy}", Position = at, ZIndex = DeckZ };
            node.AddChild(new Sprite2D
            {
                Texture = tex,
                Centered = false,
                // Anchor on the cell's back corner (centre - half a tile height), then down by the deck's height.
                Offset = new Vector2(0, -IsoMath.TileHeight * 0.5f + Decks.Lift) - Decks.Anchor,
                TextureFilter = TextureFilterEnum.Nearest,
            });
            AddAreaChild(node, group);
        }
        // Land tiles on top of the posts where a pier meets the shore (the floor layer sits under the decks).
        foreach ((int lx, int ly) in DockDecks.LandCovers(map))
        {
            if (FloorTileOf(map, lx, ly) is not { } tex) continue;
            int wx = lx + ox, wy = ly + oy;
            var node = new Node2D { Name = $"LandCover_{wx}_{wy}", Position = ToGodot(MapData.CellToWorld(wx, wy)), ZIndex = LandCoverZ };
            node.AddChild(new Sprite2D
            {
                Texture = tex,
                Centered = false,
                Offset = new Vector2(-IsoMath.TileWidth * 0.5f, -IsoMath.TileHeight * 0.5f),
                TextureFilter = TextureFilterEnum.Nearest,
            });
            AddAreaChild(node, group);
        }
        GD.Print($"LevelBuilder: placed {pieces.Count} dock deck piece(s).");
    }

    /// <summary>The floor tile already painted on <paramref name="map"/> at (<paramref name="x"/>, <paramref name="y"/>), as a texture.</summary>
    private Texture2D? FloorTileOf(MapData map, int x, int y)
    {
        if (Floor?.TileSet is not { } ts || GridwrightTiles.FloorAt(map, x, y) is not { } f) return null;
        if (ts.GetSource(f.Source) is not TileSetAtlasSource src) return null;
        return new AtlasTexture { Atlas = src.Texture, Region = src.GetTileTextureRegion(new Vector2I(f.AtlasX, f.AtlasY)) };
    }

    /// <summary>
    /// Shadows are flat sprites at z -5 over empty ground, so in a room they spill over the walls into the void outside.
    /// This covers every cell around the room that has no floor (the room walls' cells and the void beyond them, a few
    /// cells deep, further than any shadow reaches) with the clear colour at z -4: above the shadows (-5), below
    /// everything standing up (walls, furniture, characters at 0). Shadows stay on the room floor, which is not covered;
    /// outdoor areas have no room walls and never get one.
    /// </summary>
    private static Node2D BuildShadowMask(MapData map, int ox, int oy)
    {
        const int Reach = 5; // cells beyond the map
        var polys = new List<Vector2[]>();
        for (int y = -Reach; y < map.Height + Reach; y++)
        for (int x = -Reach; x < map.Width + Reach; x++)
        {
            char g = map.GlyphAt(x, y);
            if (!MapLegend.IsVoid(g) && g != MapLegend.RoomWall) continue; // floor (also under furniture and in the doorway)
            polys.Add(ToGodot(MapData.CellDiamond(x + ox, y + oy)));
        }
        return new ShadowMask(polys) { Name = $"ShadowMask_{ox}_{oy}", ZIndex = ShadowMaskZ };
    }

    /// <summary>z_index of the room shadow mask: between the shadows (-5, see PropInstance / CharacterSprite) and the floor-standing things at 0.</summary>
    public const int ShadowMaskZ = -4;

    private sealed partial class ShadowMask : Node2D
    {
        private readonly List<Vector2[]> _cells;
        public ShadowMask(List<Vector2[]> cells) => _cells = cells;

        public override void _Draw()
        {
            Color clear = RenderingServer.GetDefaultClearColor();
            foreach (Vector2[] c in _cells) DrawColoredPolygon(c, clear);
        }
    }

    private void SpawnEnemies(string areaId, MapData map, int ox, int oy, string group, IReadOnlyCollection<string> defeated)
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
            string key = AreaTransitions.SpawnKey(spawn.X, spawn.Y); // area-local, as saves store it
            if (defeated.Contains(key)) continue; // stays dead (no respawn rule yet)
            if (EnemyScene.Instantiate() is not Enemy enemy) continue;
            int wx = spawn.X + ox, wy = spawn.Y + oy;
            enemy.Name = $"Enemy_{wx}_{wy}";
            enemy.Position = ToGodot(MapData.CellToWorld(wx, wy));
            enemy.Map = Map;
            if (EnemyOverride != null) enemy.Data = EnemyOverride;
            enemy.AreaId = areaId; // for the EnemyKilled event (quests count kills per area)
            enemy.Defeated += () => State.Area(areaId).MarkDefeated(key);
            AddAreaChild(enemy, group); // direct child of the y-sorted level, like the props and the player
            count++;
        }
        GD.Print($"LevelBuilder: spawned {count} of {map.EnemySpawns.Count} enemies in '{areaId}'.");
    }

    /// <summary>Stands the area's NPCs on their cells. They have no run state: they are always there when the area loads.</summary>
    private void SpawnNpcs(string areaId, AreaData? area, int ox, int oy, string group)
    {
        if (area == null || area.Npcs.Count == 0) return;
        if (NpcScene == null)
        {
            GD.PushWarning("LevelBuilder: area lists NPCs but NpcScene is not set.");
            return;
        }
        foreach (NpcPlacementData? p in area.Npcs)
        {
            if (p?.Npc == null || NpcScene.Instantiate() is not Npc npc) continue;
            npc.Name = $"Npc_{p.Npc.Id}";
            npc.Configure(p.Npc, areaId, p.Facing);
            npc.Position = ToGodot(MapData.CellToWorld(p.CellX + ox, p.CellY + oy));
            AddAreaChild(npc, group); // direct child of the y-sorted level, like the props, enemies and the player
        }
    }

    /// <summary>Stands the area's chests on their cells. An opened chest (saved on the world state) spawns already open and empty.</summary>
    private void SpawnChests(string areaId, AreaData? area, int ox, int oy, string group)
    {
        if (area == null || area.Chests.Count == 0) return;
        if (ChestScene == null)
        {
            GD.PushWarning("LevelBuilder: area lists chests but ChestScene is not set.");
            return;
        }
        Player? player = Player as Player;
        foreach (ChestPlacementData? p in area.Chests)
        {
            if (p?.Chest == null || ChestScene.Instantiate() is not Chest chest) continue;
            chest.Name = $"Chest_{p.Chest.Id}";
            chest.Configure(p.Chest, areaId, State, State.IsOpened(areaId, p.Chest.Id), player);
            chest.Position = ToGodot(MapData.CellToWorld(p.CellX + ox, p.CellY + oy));
            AddAreaChild(chest, group);
        }
    }

    /// <summary>Puts the player at <paramref name="local"/> in the area if the feet fit there, else at its start.</summary>
    private void PlacePlayer(string areaId, Vector2? local)
    {
        if (Player == null || Layout == null || Map == null) return;
        MapData own = Layout.MapOf(areaId);
        System.Numerics.Vector2 start = Layout.ToWorld(areaId, AreaTransitions.SafePosition(own, null));
        System.Numerics.Vector2 pos = start;
        if (local is { } l)
        {
            System.Numerics.Vector2 wanted = Layout.ToWorld(areaId, ToNum(l));
            if (Map.EllipseFits(wanted, MapData.FeetHalfWidth, MapData.FeetHalfHeight)) pos = wanted;
        }
        if (Player is Player p) p.StopMoving();
        Player.Position = ToGodot(pos);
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

    /// <summary>Camera limits around the loaded areas (no snap: walking across a join keeps the camera continuous).</summary>
    private void SetCameraLimits()
    {
        if (Camera == null || Layout == null || _loaded.Count == 0) return;
        (System.Numerics.Vector2 min, System.Numerics.Vector2 max) = Layout.Bounds(_loaded);
        // Small rooms: grow the limits around the room's middle to at least a screen (at the widest zoom), so the
        // camera centres the room instead of pinning it to a corner.
        Vector2 view = GetViewportRect().Size / (Camera is CameraRig rig ? rig.MinZoom : Mathf.Max(0.01f, Camera.Zoom.X));
        Vector2 mid = ToGodot((min + max) * 0.5f);
        min = new System.Numerics.Vector2(Mathf.Min(min.X, mid.X - view.X / 2 + CameraMargin), Mathf.Min(min.Y, mid.Y - view.Y / 2 + CameraMargin));
        max = new System.Numerics.Vector2(Mathf.Max(max.X, mid.X + view.X / 2 - CameraMargin), Mathf.Max(max.Y, mid.Y + view.Y / 2 - CameraMargin));
        Camera.LimitLeft = (int)min.X - CameraMargin;
        Camera.LimitTop = (int)min.Y - CameraMargin;
        Camera.LimitRight = (int)max.X + CameraMargin;
        Camera.LimitBottom = (int)max.Y + CameraMargin;
    }

    private static Vector2 ToGodot(System.Numerics.Vector2 v) => new(v.X, v.Y);
    private static System.Numerics.Vector2 ToNum(Vector2 v) => new(v.X, v.Y);

    private static Vector2[] ToGodot(System.Numerics.Vector2[] pts)
    {
        var result = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++) result[i] = ToGodot(pts[i]);
        return result;
    }
}
