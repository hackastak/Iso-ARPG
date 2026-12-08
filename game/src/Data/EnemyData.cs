using Game.Core.Combat;
using Game.Core.Stats;
using Godot;

namespace Game.Data;

/// <summary>
/// An enemy type, as data. The same Enemy.tscn becomes a different enemy by swapping this resource.
/// Sample: resources/enemies/bandit.tres.
/// </summary>
[GlobalClass]
public partial class EnemyData : Resource
{
    /// <summary>Enemy type id for quests and events (e.g. "bandit"); empty = the resource file name.</summary>
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "Enemy";

    /// <summary>The id, falling back to the resource file name when Id is empty.</summary>
    public string ResolvedId => !string.IsNullOrWhiteSpace(Id) ? Id.Trim() : ResourcePath.GetFile().GetBaseName();

    [ExportGroup("Stats")]
    /// <summary>
    /// Max health, damage bonus, armour and move-speed multiplier: the same <see cref="StatsData"/> the player uses
    /// (sample: resources/stats/bandit_stats.tres). Empty = <see cref="FallbackStats"/>.
    /// </summary>
    [Export] public StatsData? Stats { get; set; }
    /// <summary>
    /// Base top speed in px/s along the fastest screen direction (same convention as Player.Speed). The Stats MoveSpeed
    /// multiplier scales it.
    /// </summary>
    [Export(PropertyHint.Range, "0,1000,1")] public float Speed { get; set; } = 90f;
    /// <summary>0 = full knockback, 1 = immune.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float KnockbackResistance { get; set; } = 0.2f;
    /// <summary>Seconds of flinch after a hit (interrupts its attack). 0 = never flinches.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float HurtStun { get; set; } = 0.2f;

    [ExportGroup("Behaviour (ground px)")]
    /// <summary>Starts chasing when the player is this close and visible.</summary>
    [Export(PropertyHint.Range, "0,2000,1")] public float AggroRange { get; set; } = 220f;
    /// <summary>Gives up the chase beyond this distance.</summary>
    [Export(PropertyHint.Range, "0,4000,1")] public float LeashRange { get; set; } = 380f;
    /// <summary>
    /// Seconds an enemy keeps hunting (towards where it last saw the player) without line of sight before giving up.
    /// Starting a chase always needs line of sight.
    /// </summary>
    [Export(PropertyHint.Range, "0,30,0.1")] public float LoseSightTime { get; set; } = 4f;
    /// <summary>Starts an attack when this close.</summary>
    [Export(PropertyHint.Range, "0,500,1")] public float AttackRange { get; set; } = 34f;

    [ExportGroup("Attack")]
    [Export] public AttackData? Attack { get; set; }

    [ExportGroup("Loot")]
    /// <summary>What it drops on death (optional). Sample: resources/loot/bandit_loot.tres.</summary>
    [Export] public LootTableData? Loot { get; set; }

    [ExportGroup("Look")]
    /// <summary>Gridwright character to draw (e.g. resources/characters/skeleton.tres). Empty = the scene's own.</summary>
    [Export] public CharacterSpriteData? Sprite { get; set; }

    [ExportGroup("Placeholder look")]
    /// <summary>Colour of the old polygon body; only used if the enemy scene still has a Visual/Body polygon.</summary>
    [Export] public Color BodyColor { get; set; } = new(0.55f, 0.22f, 0.2f);

    /// <summary>Used when <see cref="Stats"/> is empty: 40 health, no bonuses (the old EnemyData defaults).</summary>
    public static BaseStats FallbackStats => new(40f, 0f, 0f, 1f);

    /// <summary>The base stats this enemy starts from.</summary>
    public BaseStats BaseStats => Stats?.ToCore() ?? FallbackStats;

    public EnemyBrainConfig ToBrainConfig()
    {
        AttackData a = Attack ?? new AttackData();
        return new EnemyBrainConfig
        {
            AggroRange = AggroRange,
            LeashRange = Mathf.Max(LeashRange, AggroRange),
            LoseSightTime = LoseSightTime,
            AttackRange = AttackRange,
            AttackStartup = a.Startup,
            AttackActive = a.Active,
            AttackRecovery = a.Recovery,
            AttackCooldown = a.Cooldown,
            HurtStun = HurtStun,
        };
    }
}
