using System;
using Game.Core;
using Game.Core.Audio;
using Game.Core.Combat;
using Game.Nodes.Audio;
using Godot;

namespace Game.Nodes.Combat;

/// <summary>
/// The area that RECEIVES hits. Lives on physics layer <c>hurtbox</c> (5), masks nothing, and is only detected
/// (monitorable). <see cref="Hitbox"/> finds it, checks factions and calls <see cref="ReceiveHit"/>.
/// The collision shape is generated: a ground-plane ellipse of <see cref="Radius"/> around the owner's feet.
/// </summary>
public partial class Hurtbox : Area2D
{
    [Export] public Faction Faction { get; set; } = Faction.Enemy;
    [Export] public Health? Health { get; set; }

    /// <summary>Ground radius of the hurt area around the feet.</summary>
    [Export(PropertyHint.Range, "1,200,1")] public float Radius { get; set; } = 14f;

    /// <summary>
    /// Armour rating: damage taken x 100 / (100 + Armor). Set from the owner's Armor stat (player: StatsData + gear;
    /// enemies: EnemyData.Stats), so don't edit it on the node.
    /// </summary>
    [Export(PropertyHint.Range, "0,1000,0.5,or_greater")] public float Armor { get; set; } = 0f;

    /// <summary>What flashes on hit (usually the "Visual" node). Optional.</summary>
    [Export] public CanvasItem? FlashTarget { get; set; }
    [Export] public Color FlashColor { get; set; } = new(3f, 3f, 3f);
    [Export(PropertyHint.Range, "0,1,0.01")] public float FlashTime { get; set; } = 0.12f;

    /// <summary>Raised after a hit was applied (not for ignored hits). Source is the attacking body, if known.</summary>
    public event Action<HitData, DamageResult, Node2D?>? HitReceived;

    /// <summary>The body this hurtbox belongs to (its parent).</summary>
    public Node2D? Body => GetParent() as Node2D;

    public bool Enabled { get; private set; } = true;

    private Tween? _flash;

    public override void _Ready()
    {
        CollisionLayer = CollisionLayers.Hurtbox;
        CollisionMask = 0;
        Monitoring = false;
        Monitorable = true;
        Health ??= GetParent()?.GetNodeOrNull<Health>("Health");
        CombatShapes.EnsureEllipse(this, Radius);
    }

    public void SetEnabled(bool enabled)
    {
        Enabled = enabled;
        SetDeferred(Area2D.PropertyName.Monitorable, enabled);
    }

    public DamageResult ReceiveHit(HitData hit, Node2D? source)
    {
        if (!Enabled || Health == null || Health.IsDead) return DamageResult.Ignored;
        float dmg = DamageCalc.Compute(hit.Damage, DamageCalc.ArmorMultiplier(Armor));
        DamageResult r = Health.TakeDamage(dmg);
        if (!r.Applied) return r;

        Flash();
        HitReceived?.Invoke(hit, r, source);
        AudioDirector.PlayAt(Faction == Faction.Player ? CueIds.PlayerHurt : CueIds.HitEnemy, Body?.GlobalPosition ?? GlobalPosition);
        CombatFx.Instance?.OnHit(this, hit, r);
        return r;
    }

    /// <summary>The hit flash on <see cref="FlashTarget"/> (also used for damage that doesn't come from a hit, like starvation).</summary>
    public void Flash()
    {
        if (FlashTarget == null || FlashTime <= 0f) return;
        _flash?.Kill();
        FlashTarget.Modulate = FlashColor;
        _flash = CreateTween();
        _flash.TweenProperty(FlashTarget, CanvasItem.PropertyName.Modulate.ToString(), Colors.White, FlashTime);
    }
}
