using Game.Core;
using Game.Core.Animation;
using Game.Core.Audio;
using Game.Core.Combat;
using Game.Core.Pointer;
using Game.Core.Stats;
using Game.Data;
using Game.Nodes.Audio;
using Game.Nodes.Combat;
using Game.Nodes.Items;
using Game.Nodes.Visual;
using Godot;
using System;

namespace Game.Nodes;

/// <summary>
/// Thin Godot adapter: reads input, asks <see cref="IsoMath"/> for a direction, moves the body, and runs the basic
/// attack (startup / active / recovery from an <see cref="AttackData"/>) aimed at the mouse cursor (see
/// <see cref="MouseAimTimeout"/> for when it falls back to the facing direction). The click-to-move controller drives
/// <see cref="ClickMoveDirection"/> and <see cref="RequestAttack"/>; WASD always wins over a click move.
/// Stats: <see cref="BaseStats"/> plus whatever the child <see cref="PlayerInventory"/> has equipped, combined in a Core
/// <see cref="StatBlock"/> (<see cref="Stats"/>) that drives max health, attack damage, armour and move speed.
/// Node origin is at the character's feet (Y-sort friendly). The look is a Gridwright character
/// (<see cref="CharacterSprite"/> at Visual/Character, the knight by default) facing <see cref="FacingIndex"/>.
/// </summary>
public partial class Player : CharacterBody2D
{
    [Signal] public delegate void FacingChangedEventHandler(int index);
    [Signal] public delegate void DiedEventHandler();

    /// <summary>ScreenSpace: WASD = screen directions with vertical speed halved.
    /// IsoAxis: WASD follows the isometric ground axes (W = up-right on screen).</summary>
    [Export] public IsoMoveMode MoveMode { get; set; } = IsoMoveMode.ScreenSpace;

    /// <summary>Top speed in pixels/second along the fastest screen direction.</summary>
    [Export(PropertyHint.Range, "0,1000,1,or_greater")] public float Speed { get; set; } = 220f;

    [Export(PropertyHint.Range, "0,10000,1,or_greater")] public float Acceleration { get; set; } = 1800f;
    [Export(PropertyHint.Range, "0,10000,1,or_greater")] public float Friction { get; set; } = 1500f;

    /// <summary>Vertical squash of the ground plane. 0.5 matches 2:1 (64x32) tiles.</summary>
    [Export(PropertyHint.Range, "0.1,1,0.01")] public float VerticalScale { get; set; } = IsoMath.DefaultYScale;

    [ExportGroup("Stats and items")]
    /// <summary>Base stats before equipment. Default: resources/stats/player_base.tres. Its MaxHealth replaces the
    /// Health node's. If empty, Health's MaxHealth is used and the other stats are neutral.</summary>
    [Export] public StatsData? BaseStats { get; set; }
    [Export] public PlayerInventory? Inventory { get; set; }

    [ExportGroup("Combat")]
    /// <summary>The basic attack. Default: resources/attacks/player_basic.tres.</summary>
    [Export] public AttackData? Attack { get; set; }
    /// <summary>A press this many seconds before the attack is ready still counts (feels less "eaten").</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float AttackBufferTime { get; set; } = 0.15f;
    /// <summary>0 = full knockback when hit, 1 = immune.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float KnockbackResistance { get; set; } = 0f;
    /// <summary>How fast knockback bleeds off (px/s²).</summary>
    [Export(PropertyHint.Range, "0,10000,10")] public float KnockbackDeceleration { get; set; } = 1400f;

    [Export] public Health? Health { get; set; }
    [Export] public Hurtbox? Hurtbox { get; set; }
    [Export] public Hitbox? Hitbox { get; set; }
    [Export] public SwingArc? Swing { get; set; }

    [ExportGroup("Mouse aim")]
    /// <summary>Attacks aim at the mouse cursor once the mouse has been used. After this many seconds with no mouse
    /// movement, clicks or attacks they follow the facing instead (keyboard-only play never uses the cursor). 0 = the
    /// cursor keeps steering once used. Attacking keeps it alive, so standing still and attacking at a parked cursor works.</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float MouseAimTimeout { get; set; } = 6f;

    /// <summary>Current 8-direction facing: 0 E, 1 SE, 2 S, 3 SW, 4 W, 5 NW, 6 N, 7 NE.</summary>
    public int FacingIndex { get; private set; } = 2;

    public bool IsDead { get; private set; }

    /// <summary>The hunger meter (child node "Hunger"), or null if the scene has none.</summary>
    public Survival.HungerController? Hunger => _hunger ??= GetNodeOrNull<Survival.HungerController>("Hunger");
    private Survival.HungerController? _hunger;

    /// <summary>The camp actions (child node "Camp"): setting up a camp from a kit and resting at it. Null if the scene has none.</summary>
    public Camp.CampController? Camp => _camp ??= GetNodeOrNull<Camp.CampController>("Camp");
    private Camp.CampController? _camp;

    /// <summary>While true (e.g. during a door fade) movement input is ignored and attacks can't start.</summary>
    public bool InputLocked { get; set; }
    public bool IsAttacking => _attack.IsRunning;

    /// <summary>Set every physics tick by the click-to-move controller: the velocity direction (length at most 1, the
    /// game's movement convention) to walk in when no movement key is held. Zero = no click move.</summary>
    public System.Numerics.Vector2 ClickMoveDirection { get; set; }

    /// <summary>Optional: maps the cursor's world position to the point an attack should aim at (the controller returns the
    /// feet of the enemy under the cursor, so aiming at an enemy's body hits the enemy). Null result = the cursor itself.</summary>
    public Func<Vector2, Vector2?>? AimAssist { get; set; }

    /// <summary>Where the swing would go now if it started: the mouse cursor if mouse aim is active, else the facing.</summary>
    public System.Numerics.Vector2 CurrentAim => AimMath.Choose(_requestedAim, MouseAim(), FacingIndex);

    /// <summary>Final stats (base + equipment). Read-only use outside the player; changes go through items.</summary>
    public StatBlock Stats { get; } = new();

    /// <summary>Attack damage after the Damage stat.</summary>
    public float AttackDamage => CombatantStats.AttackDamage(Stats, Attack?.Damage ?? 0f);

    private Node2D? _facingMarker;
    private Node2D? _visual;
    private CharacterSprite? _sprite;
    private float _hurtLeft;
    private readonly StuckDetector _stuck = new() { TimeToStuck = 1.0f };
    private readonly FootstepTimer _footsteps = new();

    /// <summary>Set by LevelBuilder. Used only by the stuck-in-a-gap safety net; optional.</summary>
    public MapData? Map { get; set; }
    private AttackTimeline _attack = new(0, 0, 0);
    private Cooldown _cooldown = new(0);
    private Knockback _knockback;
    private Vector2 _moveVelocity;
    private float _attackBuffer;
    private System.Numerics.Vector2 _swingDir = new(0, 1);
    private readonly MouseAimTracker _mouseAim = new();
    private System.Numerics.Vector2? _requestedAim;
    private float _speedMultiplier = 1f;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        _facingMarker = GetNodeOrNull<Node2D>("Visual/FacingMarker");
        _visual = GetNodeOrNull<Node2D>("Visual");
        _sprite = GetNodeOrNull<CharacterSprite>("Visual/Character");
        Health ??= GetNodeOrNull<Health>("Health");
        Hurtbox ??= GetNodeOrNull<Hurtbox>("Hurtbox");
        Hitbox ??= GetNodeOrNull<Hitbox>("Hitbox");
        Swing ??= GetNodeOrNull<SwingArc>("SwingArc");

        Attack ??= new AttackData();
        _attack = new AttackTimeline(Attack.Startup, Attack.Active, Attack.Recovery);
        _cooldown = new Cooldown(Attack.Cooldown);

        if (Hurtbox != null)
        {
            Hurtbox.Faction = Faction.Player;
            Hurtbox.HitReceived += OnHitReceived;
        }
        if (Hitbox != null)
        {
            Hitbox.Faction = Faction.Player;
            Hitbox.SetRadius(Attack.HitboxRadius);
        }
        if (Health != null) Health.Died += OnDied;

        SetUpStats();
        UpdateMarker();
    }

    /// <summary>Stops walking at once (used when the level moves the player to another area).</summary>
    public void StopMoving()
    {
        _moveVelocity = Vector2.Zero;
        Velocity = Vector2.Zero;
    }

    public override void _Input(InputEvent @event)
    {
        // Any mouse movement or click switches mouse aim on (tiny jitters of under a pixel don't).
        if (@event is InputEventMouseMotion motion && motion.Relative.LengthSquared() >= 1f) _mouseAim.Notify();
        else if (@event is InputEventMouseButton { Pressed: true }) _mouseAim.Notify();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (IsDead || InputLocked || !@event.IsActionPressed(InputSetup.Attack)) return;
        RequestAttack(null);
    }

    /// <summary>
    /// Asks for an attack: it starts as soon as the cooldown allows (a request up to <see cref="AttackBufferTime"/> early
    /// still counts). <paramref name="aim"/> is the perceived direction to swing in (a unit vector, see
    /// <see cref="AimMath"/>); null = the mouse cursor if mouse aim is active, else the facing.
    /// </summary>
    public void RequestAttack(System.Numerics.Vector2? aim)
    {
        if (IsDead || InputLocked) return;
        _requestedAim = aim;
        _attackBuffer = AttackBufferTime > 0f ? AttackBufferTime : 0.0001f;
    }

    /// <summary>The direction from the feet to the mouse cursor (or the assisted point), or null when mouse aim is off or the cursor is on the player.</summary>
    private System.Numerics.Vector2? MouseAim()
    {
        if (!_mouseAim.Active) return null;
        Vector2 cursor = GetGlobalMousePosition();
        Vector2 point = AimAssist?.Invoke(cursor) ?? cursor;
        return AimMath.Direction(GlobalPosition.ToNumerics(), point.ToNumerics(), VerticalScale);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _knockback.Tick(dt, KnockbackDeceleration);
        _mouseAim.Timeout = MouseAimTimeout;
        _mouseAim.Tick(dt);

        if (IsDead)
        {
            Velocity = _knockback.Velocity.ToGodot();
            MoveAndSlide();
            UpdateSprite(dt);
            return;
        }

        UpdateAttack(dt);

        Vector2 input = InputLocked ? Vector2.Zero : Input.GetVector("move_left", "move_right", "move_up", "move_down");
        System.Numerics.Vector2 dir = IsoMath.MoveDirection(
            new System.Numerics.Vector2(input.X, input.Y), MoveMode, VerticalScale);
        // Movement keys win; with none held, a click move (already a ground-plane velocity direction) steers.
        bool keys = input.LengthSquared() > 0.0001f;
        if (!keys && !InputLocked && ClickMoveDirection != System.Numerics.Vector2.Zero) dir = ClickMoveDirection;
        bool moving = dir != System.Numerics.Vector2.Zero;

        float speed = Speed * _speedMultiplier * (_attack.IsRunning && Attack != null ? Attack.MoveSpeedMultiplier : 1f);
        Vector2 target = new Vector2(dir.X, dir.Y) * speed;
        float rate = moving ? Acceleration : Friction;
        _moveVelocity = _moveVelocity.MoveToward(target, rate * dt);
        Velocity = _moveVelocity + _knockback.Velocity.ToGodot();
        MoveAndSlide();
        EscapeGapIfStuck(dt, moving ? target.Length() : 0f);
        if (_footsteps.Update(GetRealVelocity().Length(), dt)) AudioDirector.Footstep(GlobalPosition, StandingOnDeck());

        // Facing is locked during a swing so the hit goes where the swing started.
        if (dir != System.Numerics.Vector2.Zero && !_attack.IsRunning)
        {
            System.Numerics.Vector2 seen = IsoMath.GroundToPerceived(dir, VerticalScale);
            int idx = IsoMath.DirectionIndex(seen, FacingIndex);
            if (idx != FacingIndex)
            {
                FacingIndex = idx;
                UpdateMarker();
                EmitSignal(SignalName.FacingChanged, idx);
            }
        }
        UpdateSprite(dt);
    }

    /// <summary>
    /// Safety net: holding a direction for a second without getting anywhere while wedged in a gap (overlapping
    /// something, or in a dead-end sliver) moves the player to the nearest open spot. Pressing against a wall in the
    /// open does nothing. The gaps themselves are closed by whole-cell prop footprints; this covers anything missed.
    /// </summary>
    private void EscapeGapIfStuck(float dt, float wantedSpeed)
    {
        _stuck.Tick(dt, wantedSpeed, GetRealVelocity().Length());
        if (!_stuck.IsStuck || Map == null) return;
        _stuck.Reset();
        if (Map.FindGapEscape(GlobalPosition.ToNumerics()) is { } to)
        {
            GlobalPosition = to.ToGodot();
            _moveVelocity = Vector2.Zero;
            GD.Print($"Player: was wedged in a gap, moved to {to}.");
        }
    }

    /// <summary>True if the feet are on a dock deck (wooden steps).</summary>
    private bool StandingOnDeck()
    {
        if (Map == null) return false;
        (int x, int y) = MapData.WorldToCell(new System.Numerics.Vector2(Position.X, Position.Y));
        return Map.IsDeck(x, y);
    }

    /// <summary>Shows the animation for what the player is doing (see <see cref="CharacterAnimator"/>).</summary>
    private void UpdateSprite(float dt)
    {
        if (_sprite == null) return;
        if (_hurtLeft > 0f) _hurtLeft = Mathf.Max(0f, _hurtLeft - dt);
        float speed = IsoMath.GroundToPerceived(_moveVelocity.ToNumerics(), VerticalScale).Length();
        _sprite.Display(dt, new CharacterPose(IsDead, _hurtLeft > 0f, _attack.Phase, _attack.PhaseProgress, speed), FacingIndex);
    }

    private void UpdateAttack(float dt)
    {
        _cooldown.Tick(dt);
        if (_attackBuffer > 0f)
        {
            _attackBuffer = Mathf.Max(0f, _attackBuffer - dt);
            if (_attackBuffer <= 0f) _requestedAim = null; // an unused request must not steer a later attack
        }

        if (_attack.IsRunning)
            _attack.Tick(dt);
        else if (_attackBuffer > 0f && _cooldown.Ready)
            StartAttack();

        if (_attack.JustEnteredActive && Hitbox != null && Attack != null)
        {
            Hitbox.BeginSwing(Attack.ToHit(_swingDir, Faction.Player) with { Damage = AttackDamage });
            AudioDirector.PlayAt(CueIds.PlayerSwing, GlobalPosition);
        }
        if (Hitbox != null) Hitbox.Active = _attack.Phase == AttackPhase.Active;

        if (Swing != null && Attack != null)
            Swing.Display(_attack.Phase, _attack.PhaseProgress, _swingDir, Attack.Reach + Attack.HitboxRadius, Attack.ArcDegrees);
    }

    private void StartAttack()
    {
        if (Attack == null) return;
        _attackBuffer = 0f;
        _cooldown.Duration = Attack.Cooldown;
        _cooldown.TryTrigger();
        _attack.Configure(Attack.Startup, Attack.Active, Attack.Recovery);
        // Swing toward the request / cursor / facing. The hitbox and swing arc use the exact direction; the sprite faces
        // the nearest of its 8 directions.
        _swingDir = AimMath.Choose(_requestedAim, MouseAim(), FacingIndex);
        _requestedAim = null;
        _mouseAim.Touch();
        int swingFacing = AimMath.FacingIndex(_swingDir, FacingIndex);
        if (swingFacing != FacingIndex)
        {
            FacingIndex = swingFacing;
            UpdateMarker();
            EmitSignal(SignalName.FacingChanged, swingFacing);
        }
        if (Hitbox != null)
        {
            Hitbox.SetRadius(Attack.HitboxRadius);
            // Hitbox centre sits Reach ground-pixels in front of the feet (Y squashed onto the ground plane).
            Hitbox.Position = new Vector2(_swingDir.X * Attack.Reach, _swingDir.Y * Attack.Reach * VerticalScale);
        }
        _attack.Start();
    }

    /// <summary>Base stats, then equipment on top; health starts full at the final max.</summary>
    private void SetUpStats()
    {
        Inventory ??= GetNodeOrNull<PlayerInventory>("Inventory");
        if (BaseStats != null) BaseStats.ApplyBase(Stats);
        else
        {
            Stats.SetBase(StatId.MaxHealth, Health?.MaxHealth ?? 100f);
            Stats.SetBase(StatId.MoveSpeed, 1f);
        }
        if (Inventory != null)
        {
            Inventory.EnsureInitialized();
            Inventory.Equipment.ApplyTo(Stats);
            Inventory.Equipment.Changed += () => Inventory.Equipment.ApplyTo(Stats);
        }
        Health?.Configure(Stats.Get(StatId.MaxHealth));
        ApplyStats();
        Stats.Changed += ApplyStats;
    }

    /// <summary>Pushes the current stats into the components that use them.</summary>
    private void ApplyStats()
    {
        _speedMultiplier = Stats.Get(StatId.MoveSpeed);
        if (Hurtbox != null) Hurtbox.Armor = Stats.Get(StatId.Armor);
        Health?.SetMax(Stats.Get(StatId.MaxHealth));
    }

    private void OnHitReceived(HitData hit, DamageResult result, Node2D? source)
    {
        _knockback.Apply(hit.Direction, hit.KnockbackForce, KnockbackResistance, VerticalScale);
        if (result.Died || _sprite?.Sheet?.Get(CharacterAnimator.Hurt) is not { } hurt) return;
        // The hurt flinch is visual only (an attack in progress keeps playing); movement isn't interrupted.
        _hurtLeft = hurt.Duration;
        _sprite.Restart();
    }

    private void OnDied()
    {
        IsDead = true;
        _attack.Cancel();
        _attackBuffer = 0f;
        _moveVelocity = Vector2.Zero;
        if (Hitbox != null) Hitbox.Active = false;
        Hurtbox?.SetEnabled(false);
        Swing?.Display(AttackPhase.None, 1f, _swingDir, 0f, 0f);
        if (_visual != null)
        {
            // The sprite plays its death animation (and holds the last frame); also darken a little.
            // Without a sprite (placeholder look), tip over as before.
            Tween t = CreateTween().SetParallel();
            if (_sprite?.IsReady != true)
                t.TweenProperty(_visual, Node2D.PropertyName.Rotation.ToString(), Mathf.DegToRad(80f), 0.35f);
            t.TweenProperty(_visual, CanvasItem.PropertyName.Modulate.ToString(),
                _sprite?.IsReady == true ? new Color(0.7f, 0.7f, 0.7f) : new Color(0.45f, 0.45f, 0.45f), 0.7f);
        }
        EmitSignal(SignalName.Died);
    }

    private void UpdateMarker()
    {
        if (_facingMarker == null) return;
        System.Numerics.Vector2 d = IsoMath.DirectionVector(FacingIndex);
        // Marker sits on the ground ring around the feet, so squash Y like the ground plane.
        _facingMarker.Position = new Vector2(d.X * 16f, d.Y * 16f * VerticalScale);
    }
}
