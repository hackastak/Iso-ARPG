namespace Game.Core.Combat;

/// <summary>
/// Which side a hitbox or hurtbox belongs to. Both sides share the hitbox/hurtbox physics layers, so a hit only
/// lands when <see cref="CombatRules.CanHit"/> says the two factions are hostile.
/// </summary>
public enum Faction : byte
{
    Neutral = 0,
    Player = 1,
    Enemy = 2,
}

public static class CombatRules
{
    /// <summary>True if an attack from <paramref name="attacker"/> may damage <paramref name="target"/>.
    /// Same faction never hits; Neutral hurts and is hurt by everyone else.</summary>
    public static bool CanHit(Faction attacker, Faction target) => attacker != target;
}
