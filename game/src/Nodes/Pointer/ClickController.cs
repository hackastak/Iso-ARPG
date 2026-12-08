using System.Collections.Generic;
using Game.Core;
using Game.Core.Combat;
using Game.Core.Pointer;
using Game.Nodes.Chests;
using Game.Nodes.Dialogues;
using Game.Nodes.Enemies;
using Game.Nodes.Items;
using Game.Nodes.Npcs;
using Game.Nodes.UI;
using Godot;
using NVec = System.Numerics.Vector2;

namespace Game.Nodes.Pointer;

/// <summary>
/// Diablo-style mouse control (GD-19). Left click means, in this priority (Core <see cref="ClickResolver"/>): an enemy
/// under the cursor, walk in range and attack it; an item, NPC, chest, or a door/dock cell, walk there and use it like E;
/// otherwise walk to the cursor. Holding the button keeps steering toward the cursor (or keeps attacking the enemy under
/// it). Shift+click swings toward the cursor without moving. Walking follows a navigation path from the NavigationServer
/// (<see cref="PathFollower"/>); the player node is moved through <see cref="Player.ClickMoveDirection"/>, so collisions,
/// stats and footsteps all work as they do with WASD, and any WASD key cancels the click move. Clicks over UI, and
/// everything while a conversation, a door fade or boat trip, or death is going on, are ignored. The decisions are Core
/// code (<see cref="ClickResolver"/>, <see cref="ClickExecutor"/>, <see cref="PathFollower"/>); this is the thin adapter.
/// Lives in the level (group "click_controller"). See docs/controls.md.
/// </summary>
public partial class ClickController : Node
{
    public const string Group = "click_controller";

    [Export] public Player? Player { get; set; }
    [Export] public LevelBuilder? Level { get; set; }
    [Export] public DialogueController? Dialogue { get; set; }

    [ExportGroup("Click targets")]
    /// <summary>How close to a character's body (the vertical line from its feet up) a click counts as on it.</summary>
    [Export(PropertyHint.Range, "4,64,1")] public float CharacterPickRadius { get; set; } = 20f;
    /// <summary>Height of that line (px above the feet).</summary>
    [Export(PropertyHint.Range, "8,160,1")] public float CharacterPickHeight { get; set; } = 56f;
    [Export(PropertyHint.Range, "4,64,1")] public float ChestPickRadius { get; set; } = 24f;
    [Export(PropertyHint.Range, "4,128,1")] public float ChestPickHeight { get; set; } = 26f;
    [Export(PropertyHint.Range, "4,64,1")] public float PickupPickRadius { get; set; } = 18f;
    [Export(PropertyHint.Range, "4,64,1")] public float PickupPickHeight { get; set; } = 14f;
    /// <summary>Half width of a door or dock cell (a tile is 64 wide).</summary>
    [Export(PropertyHint.Range, "8,48,1")] public float DoorCellHalfWidth { get; set; } = 30f;

    [ExportGroup("Walking and attacking")]
    /// <summary>The swing starts this close (ground px) as a share of reach: reach + hitbox radius x this.</summary>
    [Export(PropertyHint.Range, "0.2,1.5,0.05")] public float AttackRangeFactor { get; set; } = 0.9f;
    /// <summary>A click on an NPC, chest or item walks until within this share of its use range.</summary>
    [Export(PropertyHint.Range, "0.3,1,0.05")] public float UseRangeFactor { get; set; } = 0.85f;
    /// <summary>Doors and docks are used when the feet are this close to the cell's centre (ground px).</summary>
    [Export(PropertyHint.Range, "2,24,1")] public float DoorArriveRadius { get; set; } = 7f;
    /// <summary>A click on an enemy keeps attacking it until it dies (or WASD, another click, Shift+click). Off: one swing per click.</summary>
    [Export] public bool ClickAttackLocksTarget { get; set; } = true;
    /// <summary>How often the path is recomputed (a moving target, a held button).</summary>
    [Export(PropertyHint.Range, "0.05,1,0.01")] public float PathRefreshInterval { get; set; } = 0.15f;
    /// <summary>With the path used up but the goal still this close (ground px), walk straight at it (the last bit around an NPC or chest).</summary>
    [Export(PropertyHint.Range, "0,200,1")] public float DirectSteerDistance { get; set; } = 72f;
    /// <summary>While the button is held, how often the cursor target is looked up again.</summary>
    [Export(PropertyHint.Range, "0.02,0.5,0.01")] public float HeldResolveInterval { get; set; } = 0.06f;
    /// <summary>While the button is held on the ground, a click ring is dropped this often.</summary>
    [Export(PropertyHint.Range, "0.1,1,0.01")] public float HeldMarkerInterval { get; set; } = 0.25f;

    /// <summary>True while a click move, walk-to-target or click attack is running.</summary>
    public bool Active => _exec.Active;

    private readonly ClickExecutor _exec = new();
    private readonly PathFollower _path = new();
    private readonly StuckDetector _stuck = new() { TimeToStuck = 0.7f };
    private readonly List<ClickTarget> _targets = new();
    private readonly List<Node?> _targetNodes = new();
    private readonly List<ClickTargetKind> _lookup = new();
    private ClickMarker? _marker;

    private Node? _targetNode;           // what the current intent is about (enemy, NPC, chest, pickup); null for a walk or a door
    private NVec _targetPoint;           // the door cell's centre (a door has no node)
    private bool _held;
    private bool _pressLatch;
    private bool _suppress;              // after WASD or an interaction: ignore the held button until it is released
    private float _resolveTimer;
    private float _repathTimer;
    private float _markerTimer;
    private bool _pathExhausted;
    private Vector2 _pathGoal;
    private Vector2 _lastFeet;
    private bool _haveLastFeet;

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        Player ??= GetTree().GetFirstNodeInGroup("player") as Player;
        Level ??= GetTree().CurrentScene as LevelBuilder ?? GetParent() as LevelBuilder;
        Dialogue ??= GetTree().GetFirstNodeInGroup(DialogueController.Group) as DialogueController;
        _marker = new ClickMarker { Name = "ClickMarker" };
        if (Level != null) Level.CallDeferred(Node.MethodName.AddChild, _marker);
        else AddChild(_marker);
        if (Player != null) Player.AimAssist = EnemyUnderCursor;
    }

    public override void _ExitTree()
    {
        if (Player != null && IsInstanceValid(Player)) Player.AimAssist = null;
    }

    // --- input -------------------------------------------------------------------------------------------------

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputSetup.Pointer) || @event is not InputEventMouseButton) return;
        if (!CanAct() || OverUi()) return;
        _held = true;
        _pressLatch = true;
        _suppress = false;
        GetViewport().SetInputAsHandled();
    }

    public override void _Input(InputEvent @event)
    {
        // The release is seen here, whatever has focus, so a button released over a panel can't stay "held".
        if (@event is InputEventMouseButton { Pressed: false } && @event.IsActionReleased(InputSetup.Pointer))
        {
            _held = false;
            _suppress = false;
        }
    }

    /// <summary>The cursor is over something that takes mouse input (a panel, a button, the dialogue box).</summary>
    private bool OverUi() => GetViewport().GuiGetHoveredControl() != null;

    /// <summary>Clicks work while the player is alive and free to act: no conversation, door fade, boat trip or path-probe overlay.</summary>
    private bool CanAct()
        => Player is { IsDead: false, InputLocked: false } && Level?.IsTravelling != true && Dialogue?.IsOpen != true
           && !PathProbe.CapturesMouse;

    private static bool MovementKeysHeld()
        => Input.GetVector("move_left", "move_right", "move_up", "move_down").LengthSquared() > 0.0001f;

    // --- per tick ----------------------------------------------------------------------------------------------

    public override void _PhysicsProcess(double delta)
    {
        if (Player == null || !IsInstanceValid(Player)) return;
        float dt = (float)delta;
        Player.ClickMoveDirection = NVec.Zero;

        if (!CanAct())
        {
            Stop(clearHeld: true);
            return;
        }
        if (_held && !Input.IsMouseButtonPressed(MouseButton.Left)) _held = false; // released while we weren't looking

        // Teleported (a load, a door): drop whatever we were doing.
        Vector2 feet = Player.GlobalPosition;
        if (_haveLastFeet && feet.DistanceTo(_lastFeet) > 160f) Stop(clearHeld: false);
        _lastFeet = feet;
        _haveLastFeet = true;

        bool press = _pressLatch;
        _pressLatch = false;
        bool pointing = press || (_held && !_suppress);
        Vector2 cursor = Player.GetGlobalMousePosition();
        bool shift = Input.IsKeyPressed(Key.Shift);

        if (MovementKeysHeld())
        {
            // WASD always wins and cancels a click move; a still-held button stays quiet until released. The one
            // exception is Shift+click: swinging toward the cursor while walking with the keys (below).
            if (_exec.Active) Stop(clearHeld: false);
            if (!(pointing && shift))
            {
                if (_held) _suppress = true;
                return;
            }
        }

        if (pointing && shift)
        {
            // Shift+click: swing toward the cursor and stay put.
            _exec.Cancel();
            _path.Clear();
            if (AimAt(cursor) is { } aim) Player.RequestAttack(aim);
            else Player.RequestAttack(null);
            return;
        }

        if (pointing)
        {
            _resolveTimer -= dt;
            if (press || _resolveTimer <= 0f)
            {
                _resolveTimer = HeldResolveInterval;
                Resolve(cursor, press);
            }
        }

        RunIntent(dt, feet);
    }

    /// <summary>Looks up what is under the cursor and starts (or, for a held walk, updates) the intent.</summary>
    private void Resolve(Vector2 cursor, bool press)
    {
        BuildTargets();
        ClickIntent intent = ClickResolver.Resolve(cursor.ToNumerics(), _targets);
        Node? node = intent.Index >= 0 && intent.Index < _targetNodes.Count ? _targetNodes[intent.Index] : null;
        bool sameAsCurrent = SameAsCurrent(intent, node);

        if (intent.Kind == ClickKind.Ground)
        {
            // A held walk follows the cursor: its point is updated in place; a press always starts afresh.
            if (!sameAsCurrent || press || _exec.Current is not { } c || c.Point != intent.Point)
            {
                _targetNode = null;
                _exec.Begin(intent, 0f);
                if (press) DropMarker(cursor, ClickMarker.GroundColor);
            }
            return;
        }
        if (sameAsCurrent && !press) return;
        _targetNode = node;
        _targetPoint = intent.Point;
        _exec.Begin(intent, RangeFor(intent.Target, node));
        _pathGoal = new Vector2(float.NaN, float.NaN);
        _repathTimer = 0f;
        DropMarker(intent.Point.ToGodot(), intent.Kind == ClickKind.Attack ? ClickMarker.AttackColor : ClickMarker.UseColor);
    }

    /// <summary>True if the intent just resolved is the one already running (same kind of target and the same enemy / NPC / chest / item / door cell).</summary>
    private bool SameAsCurrent(ClickIntent now, Node? nowNode)
    {
        if (_exec.Current is not { } cur || cur.Kind != now.Kind || cur.Target != now.Target) return false;
        return now.Target switch
        {
            ClickTargetKind.None => true,
            ClickTargetKind.Door => _targetPoint == now.Point,
            _ => ReferenceEquals(_targetNode, nowNode),
        };
    }

    private void RunIntent(float dt, Vector2 feet)
    {
        _markerTimer -= dt;
        if (!_exec.Active)
        {
            _path.Clear();
            _stuck.Reset();
            return;
        }
        ClickIntent intent = _exec.Current!.Value;
        NVec? target = TargetFeet(intent);
        ClickStep step = _exec.Step(dt, feet.ToNumerics(), target, _pathExhausted);

        switch (step.Action)
        {
            case ClickAction.Walk:
                // Ground clicks and doors stop exactly (slow at the end); chases and talks stop on range, and may close
                // the last bit straight at the target (around a body or a chest the nav path stops short of).
                WalkToward(step.Goal.ToGodot(), feet, dt,
                    precise: intent.Kind == ClickKind.Ground || intent.Target == ClickTargetKind.Door,
                    allowDirect: intent.Kind != ClickKind.Ground);
                if (_held && intent.Kind == ClickKind.Ground && _markerTimer <= 0f) DropMarker(step.Goal.ToGodot(), ClickMarker.GroundColor);
                break;
            case ClickAction.Attack:
                HaltWalk();
                Player!.RequestAttack(AimMath.Direction(feet.ToNumerics(), step.Goal, Player.VerticalScale));
                if (!_held && !ClickAttackLocksTarget) _exec.Cancel();
                break;
            case ClickAction.Interact:
                HaltWalk();
                DoInteract(intent.Target);
                if (_held) _suppress = true; // holding on an NPC must not talk again and again
                break;
            case ClickAction.GiveUp:
                HaltWalk();
                Hud.Message("Can't reach that");
                if (_held) _suppress = true;
                break;
            default: // Done, None
                HaltWalk();
                break;
        }
    }

    // --- walking -----------------------------------------------------------------------------------------------

    private void WalkToward(Vector2 goal, Vector2 feet, float dt, bool precise, bool allowDirect)
    {
        _repathTimer -= dt;
        bool goalMoved = float.IsNaN(_pathGoal.X) || _pathGoal.DistanceTo(goal) > 8f;
        if (!_path.HasPath || _repathTimer <= 0f && goalMoved || _repathTimer <= -PathRefreshInterval * 3f)
        {
            _repathTimer = PathRefreshInterval;
            ComputePath(goal, feet);
        }
        _path.SlowAtEnd = precise;
        NVec dir = _path.Direction(feet.ToNumerics());
        _pathExhausted = _path.Finished;
        if (_pathExhausted && allowDirect && Steering.GroundDistance(feet.ToNumerics(), goal.ToNumerics()) <= DirectSteerDistance)
            dir = Steering.GroundMoveDirection(feet.ToNumerics(), goal.ToNumerics()); // the last bit, straight at it

        Player!.ClickMoveDirection = dir;
        _stuck.Tick(dt, dir.Length() * Player.Speed, Player.GetRealVelocity().Length());
        if (_stuck.IsStuck)
        {
            // Pushing into something for most of a second: stop rather than grind against it.
            _stuck.Reset();
            _exec.Cancel();
            HaltWalk();
        }
    }

    private void ComputePath(Vector2 goal, Vector2 feet)
    {
        _pathGoal = goal;
        Rid map = Player!.GetWorld2D().NavigationMap;
        if (NavigationServer2D.MapGetIterationId(map) <= 0)
        {
            _path.SetPath(new[] { goal.ToNumerics() }); // the nav map isn't ready yet: walk straight there
            return;
        }
        Vector2 snapped = NavigationServer2D.MapGetClosestPoint(map, goal);
        Vector2[] points = NavigationServer2D.MapGetPath(map, feet, snapped, true);
        var list = new List<NVec>(points.Length);
        foreach (Vector2 p in points) list.Add(p.ToNumerics());
        _path.SetPath(list);
    }

    private void HaltWalk()
    {
        if (Player != null) Player.ClickMoveDirection = NVec.Zero;
        _path.Clear();
        _pathExhausted = false;
        _stuck.Reset();
        _pathGoal = new Vector2(float.NaN, float.NaN);
    }

    /// <summary>Cancels the click move (and with it the walk); optionally forgets the held button.</summary>
    private void Stop(bool clearHeld)
    {
        _exec.Cancel();
        HaltWalk();
        _pressLatch = false;
        _targetNode = null;
        if (clearHeld) _held = false;
    }

    // --- targets -----------------------------------------------------------------------------------------------

    private void BuildTargets()
    {
        _targets.Clear();
        _targetNodes.Clear();
        foreach (Node n in GetTree().GetNodesInGroup(Enemy.Group))
            if (n is Enemy { State: not EnemyState.Dead } e && IsInstanceValid(e) && !e.IsQueuedForDeletion())
                Add(ClickTargetKind.Enemy, e, e.GlobalPosition, CharacterPickRadius, CharacterPickHeight);
        foreach (Node n in GetTree().GetNodesInGroup(ItemPickup.Group))
            if (n is ItemPickup p && !p.IsQueuedForDeletion())
                Add(ClickTargetKind.Pickup, p, p.GlobalPosition, PickupPickRadius, PickupPickHeight);
        foreach (Node n in GetTree().GetNodesInGroup(Npc.Group))
            if (n is Npc { Data.Dialogue: not null } npc && !npc.IsQueuedForDeletion())
                Add(ClickTargetKind.Npc, npc, npc.GlobalPosition, CharacterPickRadius, CharacterPickHeight);
        foreach (Node n in GetTree().GetNodesInGroup(Chest.Group))
            if (n is Chest { Data: not null, IsOpen: false } chest && !chest.IsQueuedForDeletion())
                Add(ClickTargetKind.Chest, chest, chest.GlobalPosition, ChestPickRadius, ChestPickHeight);
        if (Level != null)
            foreach (Vector2 cell in Level.InteractCells())
            {
                _targets.Add(new ClickTarget(ClickTargetKind.Door, _targets.Count, cell.ToNumerics(), DoorCellHalfWidth, 0f, ClickShape.Cell));
                _targetNodes.Add(null);
            }
    }

    private void Add(ClickTargetKind kind, Node node, Vector2 feet, float radius, float height)
    {
        _targets.Add(new ClickTarget(kind, _targets.Count, feet.ToNumerics(), radius, height));
        _targetNodes.Add(node);
    }

    /// <summary>Where the intent's target stands now, or null if it is gone (dead, picked up, opened).</summary>
    private NVec? TargetFeet(ClickIntent intent)
    {
        switch (intent.Target)
        {
            case ClickTargetKind.None:
                return null;
            case ClickTargetKind.Door:
                return _targetPoint;
        }
        if (_targetNode is not Node2D n || !IsInstanceValid(n) || n.IsQueuedForDeletion() || !n.IsInsideTree()) return null;
        if (n is Enemy { State: EnemyState.Dead }) return null;
        if (n is Chest { IsOpen: true }) return null;
        if (n is ItemPickup p && !p.IsInGroup(ItemPickup.Group)) return null;
        return n.GlobalPosition.ToNumerics();
    }

    private float RangeFor(ClickTargetKind kind, Node? node)
    {
        switch (kind)
        {
            case ClickTargetKind.Enemy:
                return Player?.Attack is { } a ? a.Reach + a.HitboxRadius * AttackRangeFactor : 40f;
            case ClickTargetKind.Pickup:
                return (Player?.Inventory?.PickupRange ?? 44f) * 0.5f;
            case ClickTargetKind.Npc:
                return (node is Npc { Data: { } d } ? d.TalkRange : 56f) * UseRangeFactor;
            case ClickTargetKind.Chest:
                return (node is Chest c ? c.OpenRange : 56f) * UseRangeFactor;
            default:
                return DoorArriveRadius;
        }
    }

    private void DoInteract(ClickTargetKind kind)
    {
        switch (kind)
        {
            case ClickTargetKind.Npc when _targetNode is Npc npc:
                Dialogue?.Start(npc);
                break;
            case ClickTargetKind.Chest when _targetNode is Chest chest:
                chest.TryOpen();
                break;
            case ClickTargetKind.Pickup when _targetNode is ItemPickup pickup:
                Player?.Inventory?.TryPickup(pickup);
                break;
            case ClickTargetKind.Door:
                Level?.TryUseHere(yieldToPickups: false);
                break;
        }
        _targetNode = null;
    }

    // --- aiming ------------------------------------------------------------------------------------------------

    /// <summary>The direction an attack from the player's feet to a cursor point swings in (null if the cursor is on the player).</summary>
    private NVec? AimAt(Vector2 cursor)
    {
        Vector2 point = EnemyUnderCursor(cursor) ?? cursor;
        return AimMath.Direction(Player!.GlobalPosition.ToNumerics(), point.ToNumerics(), Player.VerticalScale);
    }

    /// <summary>
    /// Aim assist for the player's attacks: if the cursor is on an enemy's body, the enemy's feet (so a swing aimed at its
    /// torso lands on it, not above it); otherwise null.
    /// </summary>
    public Vector2? EnemyUnderCursor(Vector2 cursor)
    {
        Enemy? best = null;
        float bestDist = float.MaxValue;
        foreach (Node n in GetTree().GetNodesInGroup(Enemy.Group))
        {
            if (n is not Enemy { State: not EnemyState.Dead } e || e.IsQueuedForDeletion()) continue;
            var t = new ClickTarget(ClickTargetKind.Enemy, 0, e.GlobalPosition.ToNumerics(), CharacterPickRadius, CharacterPickHeight);
            if (ClickResolver.TryHit(t, cursor.ToNumerics(), IsoMath.DefaultYScale, out float d) && d < bestDist)
            {
                best = e;
                bestDist = d;
            }
        }
        return best?.GlobalPosition;
    }

    private void DropMarker(Vector2 world, Color color)
    {
        _marker?.Spawn(world, color);
        _markerTimer = HeldMarkerInterval;
    }
}
