using Game.Core.Stats;
using Godot;

namespace Game.Data;

/// <summary>
/// Base character stats, before equipment, for the player and every enemy. Samples: resources/stats/player_base.tres
/// (Player.BaseStats) and resources/stats/bandit_stats.tres (bandit.tres > Stats). Equipment and rolled affixes add
/// <see cref="StatModifierData"/>-style modifiers on top; the final numbers live in a Core <see cref="StatBlock"/>.
/// </summary>
[GlobalClass]
public partial class StatsData : Resource
{
    /// <summary>Hit points. Overrides the Health node's MaxHealth when assigned to a character.</summary>
    [Export(PropertyHint.Range, "1,10000,1,or_greater")] public float MaxHealth { get; set; } = 100f;
    /// <summary>Flat bonus added to every attack's base damage.</summary>
    [Export(PropertyHint.Range, "-100,1000,0.5,or_greater")] public float Damage { get; set; } = 0f;
    /// <summary>Damage taken is multiplied by 100 / (100 + Armor).</summary>
    [Export(PropertyHint.Range, "0,1000,0.5,or_greater")] public float Armor { get; set; } = 0f;
    /// <summary>Multiplier on the character's own Speed (Player.Speed, EnemyData.Speed; 1 = 100 %).</summary>
    [Export(PropertyHint.Range, "0.2,3,0.01")] public float MoveSpeed { get; set; } = 1f;

    public BaseStats ToCore() => new(MaxHealth, Damage, Armor, MoveSpeed);

    /// <summary>Writes these values as the base of <paramref name="stats"/>.</summary>
    public void ApplyBase(StatBlock stats) => ToCore().ApplyTo(stats);
}
