using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Animation;
using Game.Core.Audio;
using Game.Core.Combat;
using Game.Core.Events;
using Game.Core.Stats;
using Game.Data;
using Game.Nodes.Audio;
using Game.Nodes.Combat;
using Game.Nodes.Items;
using Game.Nodes.Visual;
using Godot;

namespace Game.Nodes.Enemies;

/// <summary>
/// Thin adapter around <see cref="EnemyBrain"/> (Idle / Chase / Attack / Hurt / Dead), configured by an
/// <see cref="EnemyData"/>. Health, armour, move speed and attack damage come from <see cref="EnemyData.Stats"/> (the
/// shared <see cref="StatsData"/>) through a Core <see cref="StatBlock"/>, exactly like the player's. Chases along the level's baked navigation map with a NavigationAgent2D (target refreshed
/// every <see cref="PathUpdateInterval"/> s), keeps a little distance from other enemies, attacks with a hitbox on
/// the player's hurtbox layer, flinches and gets knocked back when hit, drops loot from <see cref="EnemyData.Loot"/>
/// and plays its death animation, then fades out and frees itself. The look is a Gridwright character
/// (<see cref="CharacterSprite"/> at Visual/Character; <see cref="EnemyData.Sprite"/> picks which one).
/// </summary>
public partial class Enemy : CharacterBody2D
{
    public const string Group = "enemies";

    [Export] public EnemyData? Data { get; set; }

    [ExportGroup("Movement")]
    [Export(PropertyHint.Range, "0.05,2,0.05")] public float PathUpdateInterval { get; set; } = 0.2f;
    /// <summary>Other enemies closer than this (px) push this one away.</summary>
    [Export(PropertyHint.Range, "0,128,1")] public float SeparationRadius { get; set; } = 30f;
    /// <summary>Separation push speed at full overlap (px/s).</summary>
    [Export(PropertyHint.Range, "0,500,1")] public float SeparationStrength { get; set; } = 70f;
    [Export(PropertyHint.Range, "0,10000,10")] public float KnockbackDeceleration { get; set; } = 1200f;
    /// <summary>Within this many px of the last place it saw the player (and without sight), it stops and searches.</summary>
    [Export(PropertyHint.Range, "2,64,1")] public float ArriveDistance { get; set; } = 12f;
    /// <summary>How long a "stuck on a corner" recovery steering lasts once triggered (seconds).</summary>
    [Export(PropertyHint.Range, "0.05,1,0.05")] public float UnstickTime { get; set; } = 0.3f;

    [ExportGroup("Look")]
    /// <summary>Fade-out after the death animation has played (seconds).</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float DeathFadeTime { get; set; } = 0.6f;
    /// <summary>Attack wind-up tint at the end of the startup (the telegraph); lerps from white.</summary>
    [Export] public Color TelegraphTint { get; set; } = new(1.8f, 1.25f, 0.9f);
    /// <summary>Show a small health bar over the head once damaged.</summary>
    [Export] public bool ShowHealthBar { get; set; } = true;

    /// <summary>Set by LevelBuilder before the enemy enters the tree; used for line-of-sight checks. Optional.</summary>
    public MapData? Map { get; set; }

    public EnemyState State => _brain?.State ?? EnemyState.Idle;

    /// <summary>Final stats: <see cref="EnemyData.Stats"/> as the base, plus any modifier sources added later (buffs, elites).</summary>
    public StatBlock Stats { get; } = new();

    /// <summary>Top speed in px/s: EnemyData.Speed x the MoveSpeed stat.</summary>
    public float TopSpeed { get; private set; }

    private EnemyBrain? _brain;
    private Knockback _knockback;
    private float _pathTimer;
    private Player? _target;
    private System.Numerics.Vector2 _attackDir = new(0, 1);
    private Color _baseColor = Colors.White;
    private Vector2 _lastKnown;
    private bool _hasLastKnown;
    private readonly StuckDetector _stuck = new();
    private readonly StuckDetector _wedged = new() { TimeToStuck = 1.5f };
    private float _unstickLeft;
    private int _unstickSide = 1;

    private Health? _health;
    private Hurtbox? _hurtbox;
    private Hitbox? _hitbox;
    private SwingArc? _swing;
    private NavigationAgent2D? _agent;
    private Polygon2D? _body;
    private CharacterSprite? _sprite;
    private int _facing = 2;
    private float _moveSpeed;

    private static readonly List<System.Numerics.Vector2> Neighbours = new();

    public override void _Ready()
    {
        AddToGroup(Group);
        Data ??= new EnemyData();
        Data.Attack ??= new AttackData();

        CollisionLayer = CollisionLayers.Enemy;
        CollisionMask = CollisionLayers.World | CollisionLayers.Player | CollisionLayers.Enemy;

        _health = GetNodeOrNull<Health>("Health");
        _hurtbox = GetNodeOrNull<Hurtbox>("Hurtbox");
        _hitbox = GetNodeOrNull<Hitbox>("Hitbox");
        _swing = GetNodeOrNull<SwingArc>("SwingArc");
        _agent = GetNodeOrNull<NavigationAgent2D>("NavigationAgent2D");
        _body = GetNodeOrNull<Polygon2D>("Visual/Body");
        _sprite = GetNodeOrNull<CharacterSprite>("Visual/Character");
        if (_sprite != null && Data.Sprite != null && Data.Sprite != _sprite.Data) _sprite.Setup(Data.Sprite);

        if (_body != null)
        {
            _baseColor = Data.BodyColor;
            _body.Color = _baseColor;
        }
        Data.BaseStats.ApplyTo(Stats);
        _health?.Configure(Stats.Get(StatId.MaxHealth));
        ApplyStats();
        Stats.Changed += ApplyStats;
        if (_health != null)
        {
            _health.Died += OnDied;
            _health.HealthChanged += (_, _) => QueueRedraw();
        }
        if (_hurtbox != null)
        {
            _hurtbox.Faction = Faction.Enemy;
            _hurtbox.HitReceived += OnHitReceived;
        }
        if (_hitbox != null)
        {
            _hitbox.Faction = Faction.Enemy;
            _hitbox.SetRadius(Data.Attack.HitboxRadius);
        }
        if (_agent != null)
        {
            _agent.PathDesiredDistance = 10f; // turn at waypoints a little early so corners are cut, not scraped
            _agent.TargetDesiredDistance = Mathf.Max(4f, Data.AttackRange * 0.5f);
            _agent.Radius = 10f;
            _agent.AvoidanceEnabled = false; // separation below is enough for a handful of enemies
        }

        _brain = new EnemyBrain(Data.ToBrainConfig());
        // Stagger path refreshes so a group of enemies doesn't query on the same frame.
        _pathTimer = (float)GD.RandRange(0.0, PathUpdateInterval);
        _unstickSide = GD.Randf() < 0.5f ? 1 : -1;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_brain == null || Data == null) return;
        float dt = (float)delta;
        _knockback.Tick(dt, KnockbackDeceleration);

        if (_brain.State == EnemyState.Dead)
        {
            Velocity = _knockback.Velocity.ToGodot();
            MoveAndSlide();
            UpdateSprite(dt);
            return;
        }

        _target ??= GetTree().GetFirstNodeInGroup("player") as Player;
        bool alive = _target != null && IsInstanceValid(_target) && !_target.IsDead;
        System.Numerics.Vector2 me = GlobalPosition.ToNumerics();
        System.Numerics.Vector2 them = alive ? _target!.GlobalPosition.ToNumerics() : me;
        float dist = alive ? Steering.GroundDistance(me, them) : float.MaxValue;

        // Line of sight (walls and pillars block it). Idle: only checked inside aggro range, exactly as before, to
        // START a chase. Other states: checked inside leash range so a chase can tell "still seeing" from "lost".
        float losRange = _brain.State == EnemyState.Idle ? Data.AggroRange : Data.LeashRange;
        bool los = alive && dist <= losRange && (Map == null || !Map.SegmentBlocked(me, them));

        EnemyState before = _brain.State;
        _brain.Update(dt, new EnemySenses(alive, dist, los));

        if (los) { _lastKnown = _target!.GlobalPosition; _hasLastKnown = true; }
        if (_brain.State == EnemyState.Chase && before != EnemyState.Chase && alive && !_hasLastKnown)
            _lastKnown = _target!.GlobalPosition; // e.g. woke up by a hit from out of sight
        if (_brain.State == EnemyState.Idle) _hasLastKnown = false;

        if (_brain.StateChanged && _brain.State == EnemyState.Attack)
            BeginAttack(me, them);
        if (_brain.Attack.JustEnteredActive && _hitbox != null)
        {
            _hitbox.BeginSwing(Data.Attack!.ToHit(_attackDir, Faction.Enemy) with
            {
                Damage = CombatantStats.AttackDamage(Stats, Data.Attack.Damage),
            });
            AudioDirector.PlayAt(CueIds.EnemySwing, GlobalPosition);
        }
        if (_hitbox != null)
            _hitbox.Active = _brain.State == EnemyState.Attack && _brain.Attack.Phase == AttackPhase.Active;

        // Chase the player while visible, otherwise the last place it was seen (via the nav path).
        Vector2 move = Vector2.Zero;
        if (_brain.State == EnemyState.Chase)
        {
            Vector2 goal = los || !_hasLastKnown ? _target!.GlobalPosition : _lastKnown;
            move = ChaseVelocity(GlobalPosition, goal, los);
        }
        else
        {
            _stuck.Reset();
            _unstickLeft = 0f;
        }

        // Corner sticking: if we are trying to move but barely moving, steer along the wall for a moment and
        // refresh the path, instead of pushing into the corner forever.
        Vector2 desired = move;
        if (_unstickLeft > 0f && move != Vector2.Zero)
        {
            _unstickLeft -= dt;
            Vector2 n = LastWallNormal();
            if (n != Vector2.Zero)
            {
                System.Numerics.Vector2 slid = Steering.WallSlide(move.ToNumerics(), n.ToNumerics(), _unstickSide);
                move = slid.ToGodot() * move.Length();
            }
        }
        _moveSpeed = IsoMath.GroundToPerceived(move.ToNumerics()).Length();
        if (_brain.State == EnemyState.Attack)
            _facing = IsoMath.DirectionIndex(_attackDir, _facing);
        else if (_moveSpeed > 1f)
            _facing = IsoMath.DirectionIndex(IsoMath.GroundToPerceived(move.ToNumerics()), _facing);
        Velocity = move + SeparationVelocity(me) + _knockback.Velocity.ToGodot();
        MoveAndSlide();

        // Safety net: wedged in a gap for 1.5 s while trying to move -> step out to the nearest open spot.
        _wedged.Tick(dt, desired.Length(), GetRealVelocity().Length());
        if (_wedged.IsStuck)
        {
            _wedged.Reset();
            if (Map?.FindGapEscape(me) is { } escape) GlobalPosition = escape.ToGodot();
        }

        _stuck.Tick(dt, desired.Length(), GetRealVelocity().Length());
        if (_stuck.IsStuck && _brain.State == EnemyState.Chase)
        {
            _stuck.Reset();
            _unstickLeft = UnstickTime;
            _pathTimer = 0f;                 // new path next tick
            _unstickSide = -_unstickSide;    // try the other way if the first slide didn't free us
        }

        UpdateVisuals();
        UpdateSprite(dt);
    }

    private void UpdateSprite(float dt)
    {
        if (_sprite == null || _brain == null) return;
        bool attacking = _brain.State == EnemyState.Attack;
        _sprite.Display(dt, new CharacterPose(
            _brain.State == EnemyState.Dead,
            _brain.State == EnemyState.Hurt,
            attacking ? _brain.Attack.Phase : AttackPhase.None,
            attacking ? _brain.Attack.PhaseProgress : 0f,
            _brain.State == EnemyState.Chase ? _moveSpeed : 0f), _facing);
    }

    /// <summary>
    /// Velocity towards <paramref name="goal"/> along the nav path. With sight of the player the last few pixels are
    /// closed directly; without sight the enemy only ever follows the nav path (never straight through a wall) and
    /// stops once it has arrived.
    /// </summary>
    private Vector2 ChaseVelocity(Vector2 position, Vector2 goal, bool canSee)
    {
        if (_agent == null || Data == null) return Vector2.Zero;

        _pathTimer -= (float)GetPhysicsProcessDeltaTime();
        if (_pathTimer <= 0f)
        {
            _pathTimer = PathUpdateInterval;
            _agent.TargetPosition = goal;
        }

        System.Numerics.Vector2 me = position.ToNumerics();
        System.Numerics.Vector2 dir;
        // Don't query before the navigation map has synced once (the region is baked in LevelBuilder._Ready).
        bool navReady = NavigationServer2D.MapGetIterationId(_agent.GetNavigationMap()) > 0;
        float toGoal = Steering.GroundDistance(me, goal.ToNumerics());
        if (navReady && !_agent.IsNavigationFinished())
            dir = Steering.DirectionTo(me, _agent.GetNextPathPosition().ToNumerics());
        else if (canSee && toGoal > Data.AttackRange * 0.8f)
            dir = Steering.DirectionTo(me, goal.ToNumerics()); // path done (or not ready): close the last bit directly
        else
            return Vector2.Zero;

        if (!canSee && toGoal <= ArriveDistance) return Vector2.Zero; // reached the last-known spot, searching
        if (dir == System.Numerics.Vector2.Zero) return Vector2.Zero;
        // Same speed convention as the player: full speed horizontally, vertical squashed onto the ground plane.
        System.Numerics.Vector2 ground = System.Numerics.Vector2.Normalize(IsoMath.GroundToPerceived(dir));
        return new Vector2(ground.X, ground.Y * IsoMath.DefaultYScale) * TopSpeed;
    }

    /// <summary>Normal of the most recent wall/pillar contact (zero if none).</summary>
    private Vector2 LastWallNormal()
    {
        for (int i = GetSlideCollisionCount() - 1; i >= 0; i--)
        {
            KinematicCollision2D c = GetSlideCollision(i);
            if (c.GetCollider() is Enemy or Player) continue; // only static geometry counts as a wall
            return c.GetNormal();
        }
        return Vector2.Zero;
    }

    private Vector2 SeparationVelocity(System.Numerics.Vector2 me)
    {
        if (SeparationRadius <= 0f || SeparationStrength <= 0f) return Vector2.Zero;
        Neighbours.Clear();
        foreach (Node n in GetTree().GetNodesInGroup(Group))
            if (n != this && n is Enemy e && e.State != EnemyState.Dead)
                Neighbours.Add(e.GlobalPosition.ToNumerics());
        return Steering.Separation(me, Neighbours, SeparationRadius).ToGodot() * SeparationStrength;
    }

    private void BeginAttack(System.Numerics.Vector2 me, System.Numerics.Vector2 them)
    {
        if (Data?.Attack == null) return;
        System.Numerics.Vector2 d = IsoMath.GroundToPerceived(them - me);
        _attackDir = d.LengthSquared() > 1e-6f ? System.Numerics.Vector2.Normalize(d) : new System.Numerics.Vector2(0, 1);
        if (_hitbox != null)
        {
            _hitbox.SetRadius(Data.Attack.HitboxRadius);
            _hitbox.Position = new Vector2(_attackDir.X * Data.Attack.Reach, _attackDir.Y * Data.Attack.Reach * IsoMath.DefaultYScale);
        }
    }

    private void UpdateVisuals()
    {
        if (_brain == null || Data?.Attack == null) return;
        AttackPhase phase = _brain.State == EnemyState.Attack ? _brain.Attack.Phase : AttackPhase.None;
        _swing?.Display(phase, _brain.Attack.PhaseProgress, _attackDir, Data.Attack.Reach + Data.Attack.HitboxRadius, Data.Attack.ArcDegrees);
        // Telegraph: the body heats up toward red-white during the wind-up (and the attack animation winds up).
        _sprite?.SetTint(phase == AttackPhase.Startup
            ? Colors.White.Lerp(TelegraphTint, 0.7f * _brain.Attack.PhaseProgress)
            : Colors.White);
        if (_body != null)
        {
            _body.Color = phase == AttackPhase.Startup
                ? _baseColor.Lerp(new Color(1f, 0.85f, 0.6f), 0.7f * _brain.Attack.PhaseProgress)
                : _baseColor;
        }
    }

    /// <summary>Pushes the current stats into the components that use them (max health keeps current health, like the player).</summary>
    private void ApplyStats()
    {
        TopSpeed = CombatantStats.MoveSpeedPx(Stats, Data?.Speed ?? 0f);
        if (_hurtbox != null) _hurtbox.Armor = Stats.Get(StatId.Armor);
        _health?.SetMax(Stats.Get(StatId.MaxHealth));
    }

    private void OnHitReceived(HitData hit, DamageResult result, Node2D? source)
    {
        if (Data == null || _brain == null) return;
        _knockback.Apply(hit.Direction, hit.KnockbackForce, Data.KnockbackResistance);
        if (!result.Died)
        {
            _brain.NotifyHit();
            _sprite?.Restart(); // hurt again from its first frame
        }
    }

    /// <summary>Raised once when this enemy dies (LevelBuilder records it in the area's state).</summary>
    public event Action? Defeated;

    /// <summary>Area id it spawned in (set by LevelBuilder); sent with the <see cref="EnemyKilled"/> event.</summary>
    public string AreaId { get; set; } = "";

    private void OnDied()
    {
        _brain?.NotifyDeath();
        Defeated?.Invoke();
        GameEvents.Publish(new EnemyKilled(Data?.ResolvedId ?? "", AreaId));
        AudioDirector.PlayAt(CueIds.EnemyDeath, GlobalPosition);
        RemoveFromGroup(Group);
        if (_hitbox != null) _hitbox.Active = false;
        _hurtbox?.SetEnabled(false);
        _swing?.Display(AttackPhase.None, 1f, _attackDir, 0f, 0f);
        // Stop blocking the player/enemies; keep sliding against walls while the knockback runs out.
        SetDeferred(CollisionObject2D.PropertyName.CollisionLayer, 0u);
        SetDeferred(CollisionObject2D.PropertyName.CollisionMask, CollisionLayers.World);
        QueueRedraw();
        if (Data?.Loot != null) LootDropper.Drop(this, Data.Loot);
        _sprite?.SetTint(Colors.White);
        float deathAnim = _sprite?.Sheet?.Get(CharacterAnimator.Death)?.Duration ?? 0f;
        Tween t = CreateTween();
        if (deathAnim > 0f) t.TweenInterval(deathAnim + 0.3f); // let it fall and lie for a moment
        t.TweenProperty(this, CanvasItem.PropertyName.Modulate.ToString(), new Color(1, 1, 1, 0), DeathFadeTime);
        t.TweenCallback(Callable.From(QueueFree));
    }

    public override void _Draw()
    {
        if (!ShowHealthBar || _health == null || _health.IsDead || _health.Current >= _health.Max) return;
        const float w = 26f, h = 4f;
        float y = -(_sprite?.IsReady == true ? _sprite.HeadHeight + 10f : 46f);
        DrawRect(new Rect2(-w / 2 - 1, y - 1, w + 2, h + 2), new Color(0, 0, 0, 0.7f));
        DrawRect(new Rect2(-w / 2, y, w * (_health.Current / _health.Max), h), new Color(0.85f, 0.15f, 0.15f));
    }
}
