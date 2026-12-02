using Game.Core.Combat;
using Godot;

namespace Game.Data;

/// <summary>
/// One attack, as data: damage, knockback, timing, reach and feel. Used by the player and by enemies
/// (via <see cref="EnemyData.Attack"/>). Create new ones in the editor: FileSystem > New Resource > AttackData.
/// </summary>
[GlobalClass]
public partial class AttackData : Resource
{
    [Export] public string DisplayName { get; set; } = "Attack";

    [ExportGroup("Damage")]
    [Export(PropertyHint.Range, "0,500,0.5,or_greater")] public float Damage { get; set; } = 10f;
    /// <summary>Initial knockback speed (px/s on the ground plane) before the target's resistance.</summary>
    [Export(PropertyHint.Range, "0,2000,1,or_greater")] public float KnockbackForce { get; set; } = 260f;

    [ExportGroup("Timing (seconds)")]
    /// <summary>Wind-up before the hitbox is live (the telegraph).</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float Startup { get; set; } = 0.08f;
    /// <summary>How long the hitbox is live.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float Active { get; set; } = 0.10f;
    /// <summary>Follow-through after the hitbox turns off.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float Recovery { get; set; } = 0.18f;
    /// <summary>Minimum time between attack starts. Should be at least Startup + Active + Recovery.</summary>
    [Export(PropertyHint.Range, "0,5,0.01")] public float Cooldown { get; set; } = 0.40f;

    [ExportGroup("Shape")]
    /// <summary>Ground distance from the attacker's feet to the hitbox centre.</summary>
    [Export(PropertyHint.Range, "0,200,1")] public float Reach { get; set; } = 24f;
    /// <summary>Ground radius of the hitbox.</summary>
    [Export(PropertyHint.Range, "1,200,1")] public float HitboxRadius { get; set; } = 22f;
    /// <summary>Width of the placeholder swing arc (visual only).</summary>
    [Export(PropertyHint.Range, "10,360,1")] public float ArcDegrees { get; set; } = 110f;

    [ExportGroup("Feel")]
    /// <summary>Movement speed multiplier while the attack runs (0 = rooted).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float MoveSpeedMultiplier { get; set; } = 0.35f;
    /// <summary>Hit-stop (freeze) on hit, seconds.</summary>
    [Export(PropertyHint.Range, "0,0.3,0.005")] public float HitStop { get; set; } = 0.06f;
    /// <summary>Camera trauma added on hit (0..1; shake is trauma squared).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float ShakeTrauma { get; set; } = 0.3f;

    public HitData ToHit(System.Numerics.Vector2 direction, Faction source)
        => new(Damage, direction, KnockbackForce, HitStop, ShakeTrauma, source);
}
