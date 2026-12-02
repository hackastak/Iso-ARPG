using System.Numerics;

namespace Game.Core.Combat;

/// <summary>
/// Everything a single hit carries from a hitbox to a hurtbox. Engine-free; the Godot adapters add the source node.
/// </summary>
/// <param name="Damage">Raw damage before the target's reductions (see <see cref="DamageCalc"/>).</param>
/// <param name="Direction">Screen-space direction from attacker to target (normalised, may be zero).</param>
/// <param name="KnockbackForce">Initial knockback speed in px/s before the target's resistance.</param>
/// <param name="HitStop">Seconds of hit-stop this hit asks for (0 = none).</param>
/// <param name="ShakeTrauma">Camera trauma this hit adds (0..1).</param>
/// <param name="Source">Faction of the attacker.</param>
public readonly record struct HitData(
    float Damage,
    Vector2 Direction,
    float KnockbackForce,
    float HitStop,
    float ShakeTrauma,
    Faction Source);
