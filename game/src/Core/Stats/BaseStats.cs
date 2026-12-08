using System;

namespace Game.Core.Stats;

/// <summary>
/// Base character stats before any modifiers: the engine-free twin of the <c>StatsData</c> resource, shared by the player
/// and every enemy. <see cref="ApplyTo"/> writes them as a <see cref="StatBlock"/>'s base values; equipment, buffs and
/// so on then go on top as modifier sources.
/// </summary>
public readonly record struct BaseStats(float MaxHealth, float Damage, float Armor, float MoveSpeed)
{
    /// <summary>The <c>StatsData</c> defaults: 100 health, no damage bonus, no armour, 100 % move speed.</summary>
    public static BaseStats Default => new(100f, 0f, 0f, 1f);

    public void ApplyTo(StatBlock stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        stats.SetBase(StatId.MaxHealth, MaxHealth);
        stats.SetBase(StatId.Damage, Damage);
        stats.SetBase(StatId.Armor, Armor);
        stats.SetBase(StatId.MoveSpeed, MoveSpeed);
    }

    /// <summary>A new <see cref="StatBlock"/> with these as its base.</summary>
    public StatBlock ToBlock()
    {
        var block = new StatBlock();
        ApplyTo(block);
        return block;
    }
}

/// <summary>
/// How final stats turn into combat numbers, the same for the player and enemies: move speed in px/s is the body's own
/// base speed times the MoveSpeed stat, an attack hits for its own damage plus the Damage stat, and armour scales damage
/// taken by <see cref="Combat.DamageCalc.ArmorMultiplier"/>.
/// </summary>
public static class CombatantStats
{
    /// <summary>Top speed in px/s: <paramref name="baseSpeed"/> x MoveSpeed (1 = 100 %).</summary>
    public static float MoveSpeedPx(StatBlock stats, float baseSpeed) => MathF.Max(0f, baseSpeed) * stats.Get(StatId.MoveSpeed);

    /// <summary>Damage of one hit: the attack's own damage plus the Damage stat, never negative.</summary>
    public static float AttackDamage(StatBlock stats, float attackDamage) => MathF.Max(0f, attackDamage + stats.Get(StatId.Damage));

    /// <summary>Damage actually taken from a raw hit with this armour (no other reductions).</summary>
    public static float DamageTaken(StatBlock stats, float rawDamage)
        => Combat.DamageCalc.Compute(rawDamage, Combat.DamageCalc.ArmorMultiplier(stats.Get(StatId.Armor)));
}
