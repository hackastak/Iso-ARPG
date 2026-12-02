using System;

namespace Game.Core.Combat;

public enum EnemyState : byte
{
    Idle = 0,
    Chase = 1,
    Attack = 2,
    Hurt = 3,
    Dead = 4,
}

/// <summary>What the enemy knows about its target this tick (gathered by the Godot adapter).</summary>
/// <param name="TargetAlive">False if there is no target or it is dead.</param>
/// <param name="Distance">Ground distance to the target (see <see cref="Steering.GroundDistance"/>).</param>
/// <param name="CanSeeTarget">Line of sight (walls/pillars). Required to START chasing and to START an attack; while
/// chasing, losing it only starts the <see cref="EnemyBrainConfig.LoseSightTime"/> countdown.</param>
public readonly record struct EnemySenses(bool TargetAlive, float Distance, bool CanSeeTarget);

/// <summary>Tuning for <see cref="EnemyBrain"/> (the Godot side fills this from an EnemyData resource).</summary>
public sealed record EnemyBrainConfig
{
    public float AggroRange { get; init; } = 220f;
    /// <summary>Chasing stops beyond this distance. Should be &gt;= AggroRange.</summary>
    public float LeashRange { get; init; } = 360f;
    /// <summary>
    /// While chasing, how many seconds the enemy keeps hunting (towards the last place it saw the target) without
    /// line of sight before giving up and going Idle. 0 = gives up the moment it loses sight.
    /// </summary>
    public float LoseSightTime { get; init; } = 4f;
    public float AttackRange { get; init; } = 34f;
    public float AttackStartup { get; init; } = 0.35f;
    public float AttackActive { get; init; } = 0.1f;
    public float AttackRecovery { get; init; } = 0.35f;
    public float AttackCooldown { get; init; } = 1.0f;
    /// <summary>Seconds of flinch after being hit. 0 = never flinches (hits don't interrupt attacks).</summary>
    public float HurtStun { get; init; } = 0.2f;
}

/// <summary>
/// Engine-free enemy state machine: Idle -> Chase -> Attack (startup/active/recovery) -> Chase ..., Hurt on hits,
/// Dead is final. The adapter calls <see cref="Update"/> every physics tick and reads <see cref="State"/> and
/// <see cref="Attack"/> to drive movement and the hitbox.
/// </summary>
public sealed class EnemyBrain
{
    public EnemyBrainConfig Config { get; }
    public EnemyState State { get; private set; } = EnemyState.Idle;
    public AttackTimeline Attack { get; }
    public Cooldown AttackCooldown { get; }

    /// <summary>Seconds left in the Hurt state.</summary>
    public float HurtTimeLeft { get; private set; }

    /// <summary>Seconds the target has been out of sight during the current chase (0 while it is visible).</summary>
    public float TimeSinceSeen { get; private set; }

    /// <summary>True for one tick when the state changed during the last Update / Notify call.</summary>
    public bool StateChanged { get; private set; }

    public EnemyBrain(EnemyBrainConfig config)
    {
        Config = config ?? throw new ArgumentNullException(nameof(config));
        Attack = new AttackTimeline(config.AttackStartup, config.AttackActive, config.AttackRecovery);
        AttackCooldown = new Cooldown(config.AttackCooldown);
    }

    public EnemyState Update(float dt, EnemySenses senses)
    {
        StateChanged = false;
        if (State == EnemyState.Dead) return State;

        AttackCooldown.Tick(dt);

        switch (State)
        {
            case EnemyState.Idle:
                if (senses.TargetAlive && senses.CanSeeTarget && senses.Distance <= Config.AggroRange)
                    BeginChase();
                break;

            case EnemyState.Chase:
                if (senses.CanSeeTarget) TimeSinceSeen = 0f;
                else TimeSinceSeen += dt;

                if (!senses.TargetAlive || senses.Distance > Config.LeashRange || TimeSinceSeen >= Config.LoseSightTime)
                    SetState(EnemyState.Idle); // lost it: too far, dead, or out of sight for too long
                else if (senses.CanSeeTarget && senses.Distance <= Config.AttackRange && AttackCooldown.Ready)
                    BeginAttack();             // never starts a swing through a wall
                break;

            case EnemyState.Attack:
                Attack.Tick(dt);
                if (!Attack.IsRunning)
                {
                    if (senses.TargetAlive) BeginChase();
                    else SetState(EnemyState.Idle);
                }
                break;

            case EnemyState.Hurt:
                HurtTimeLeft = MathF.Max(0f, HurtTimeLeft - dt);
                if (HurtTimeLeft <= 0f)
                    // Getting hit always aggroes, even from out of sight, as long as the target is within leash range.
                {
                    if (senses.TargetAlive && senses.Distance <= Config.LeashRange) BeginChase();
                    else SetState(EnemyState.Idle);
                }
                break;
        }
        return State;
    }

    /// <summary>The enemy took a (non-lethal) hit. Flinches if <see cref="EnemyBrainConfig.HurtStun"/> &gt; 0.</summary>
    public void NotifyHit()
    {
        StateChanged = false;
        if (State == EnemyState.Dead) return;
        if (Config.HurtStun <= 0f)
        {
            if (State == EnemyState.Idle) BeginChase(); // still aggro on hit
            return;
        }
        Attack.Cancel();
        TimeSinceSeen = 0f; // being hit counts as noticing the attacker
        HurtTimeLeft = Config.HurtStun;
        SetState(EnemyState.Hurt);
    }

    public void NotifyDeath()
    {
        StateChanged = false;
        Attack.Cancel();
        SetState(EnemyState.Dead);
    }

    private void BeginChase()
    {
        // Entering Chase from Idle/Hurt/Attack: the target was just seen or just hit us, so the countdown restarts.
        // (Attack -> Chase keeps counting nothing: the attacker saw the target a moment ago.)
        TimeSinceSeen = 0f;
        SetState(EnemyState.Chase);
    }

    private void BeginAttack()
    {
        AttackCooldown.TryTrigger();
        Attack.Start();
        SetState(EnemyState.Attack);
    }

    private void SetState(EnemyState s)
    {
        if (State == s) return;
        State = s;
        StateChanged = true;
    }
}
