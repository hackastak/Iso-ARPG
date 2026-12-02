using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Combat;
using Godot;

namespace Game.Nodes.Combat;

/// <summary>
/// The area that DEALS hits. Lives on physics layer <c>hitbox</c> (4) and masks <c>hurtbox</c> (5).
/// The owner positions it, calls <see cref="BeginSwing"/> when an attack's active window opens and sets
/// <see cref="Active"/> while it is open. While active it polls overlapping hurtboxes every physics tick and hits
/// each hostile one once per swing.
/// </summary>
public partial class Hitbox : Area2D
{
    [Export] public Faction Faction { get; set; } = Faction.Enemy;

    /// <summary>Ground radius of the hit area (owners usually set this from AttackData.HitboxRadius).</summary>
    [Export(PropertyHint.Range, "1,200,1")] public float Radius { get; set; } = 20f;

    /// <summary>Raised for each hurtbox this hitbox damaged.</summary>
    public event Action<Hurtbox, DamageResult>? HitLanded;

    public bool Active { get; set; }

    private HitData _hit;
    private readonly HashSet<ulong> _alreadyHit = new();

    /// <summary>The attacking body (the parent).</summary>
    public Node2D? Attacker => GetParent() as Node2D;

    public override void _Ready()
    {
        CollisionLayer = CollisionLayers.Hitbox;
        CollisionMask = CollisionLayers.Hurtbox;
        Monitoring = true;
        Monitorable = false;
        CombatShapes.EnsureEllipse(this, Radius);
    }

    public void SetRadius(float radius)
    {
        if (Mathf.IsEqualApprox(radius, Radius)) return;
        Radius = radius;
        CombatShapes.EnsureEllipse(this, Radius);
    }

    /// <summary>Starts a new swing: forget who was hit, remember what this swing does.</summary>
    public void BeginSwing(HitData hit)
    {
        _hit = hit with { Source = Faction };
        _alreadyHit.Clear();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Active) return;
        foreach (Area2D area in GetOverlappingAreas())
        {
            if (area is not Hurtbox hurt || !hurt.Enabled) continue;
            if (!CombatRules.CanHit(Faction, hurt.Faction)) continue;
            if (!_alreadyHit.Add(hurt.GetInstanceId())) continue;

            // Knock away from the attacker's feet; fall back to the swing direction if they overlap exactly.
            System.Numerics.Vector2 dir = _hit.Direction;
            if (Attacker != null && hurt.Body != null)
            {
                Vector2 d = hurt.Body.GlobalPosition - Attacker.GlobalPosition;
                if (d.LengthSquared() > 0.01f) dir = d.Normalized().ToNumerics();
            }
            DamageResult r = hurt.ReceiveHit(_hit with { Direction = dir }, Attacker);
            if (r.Applied) HitLanded?.Invoke(hurt, r);
        }
    }
}
