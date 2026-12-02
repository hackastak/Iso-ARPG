using System;

namespace Game.Core.Combat;

public enum AttackPhase : byte
{
    /// <summary>Not attacking.</summary>
    None = 0,
    /// <summary>Wind-up (telegraph). No damage yet.</summary>
    Startup = 1,
    /// <summary>The hitbox is live.</summary>
    Active = 2,
    /// <summary>Follow-through. No damage, can't start another attack.</summary>
    Recovery = 3,
}

/// <summary>
/// Startup / active / recovery timing for one attack. Tick it with the (scaled) frame delta and read
/// <see cref="Phase"/>. <see cref="JustEnteredActive"/> is true for exactly one tick, so the adapter can reset the
/// hitbox's "already hit" list once per swing.
/// </summary>
public sealed class AttackTimeline
{
    public float Startup { get; private set; }
    public float Active { get; private set; }
    public float Recovery { get; private set; }

    public float Elapsed { get; private set; }
    public AttackPhase Phase { get; private set; }
    public bool IsRunning => Phase != AttackPhase.None;
    public bool JustEnteredActive { get; private set; }
    public bool JustFinished { get; private set; }

    public float TotalDuration => Startup + Active + Recovery;

    public AttackTimeline(float startup, float active, float recovery) => Configure(startup, active, recovery);

    public void Configure(float startup, float active, float recovery)
    {
        Startup = MathF.Max(0f, startup);
        Active = MathF.Max(0f, active);
        Recovery = MathF.Max(0f, recovery);
    }

    /// <summary>Starts (or restarts) the attack from the beginning of startup.</summary>
    public void Start()
    {
        Elapsed = 0f;
        JustFinished = false;
        Phase = PhaseAt(0f);
        JustEnteredActive = Phase == AttackPhase.Active;
        if (Phase == AttackPhase.None) JustFinished = true; // zero-length attack
    }

    /// <summary>Stops immediately (e.g. the attacker got staggered or died).</summary>
    public void Cancel()
    {
        Phase = AttackPhase.None;
        Elapsed = 0f;
        JustEnteredActive = false;
        JustFinished = false;
    }

    public AttackPhase Tick(float dt)
    {
        JustEnteredActive = false;
        JustFinished = false;
        if (Phase == AttackPhase.None) return Phase;

        AttackPhase before = Phase;
        Elapsed += MathF.Max(0f, dt);
        Phase = PhaseAt(Elapsed);

        // Entering Active counts even if a big dt skipped straight past it, so every swing gets a hit check.
        if (before == AttackPhase.Startup && Phase != AttackPhase.Startup && Active > 0f)
            JustEnteredActive = true;
        if (Phase == AttackPhase.None) JustFinished = true;
        return Phase;
    }

    /// <summary>0..1 progress through the current phase (1 when not running).</summary>
    public float PhaseProgress
    {
        get
        {
            switch (Phase)
            {
                case AttackPhase.Startup: return Startup > 0f ? Elapsed / Startup : 1f;
                case AttackPhase.Active: return Active > 0f ? (Elapsed - Startup) / Active : 1f;
                case AttackPhase.Recovery: return Recovery > 0f ? (Elapsed - Startup - Active) / Recovery : 1f;
                default: return 1f;
            }
        }
    }

    private AttackPhase PhaseAt(float t)
    {
        if (t < Startup) return AttackPhase.Startup;
        if (t < Startup + Active) return AttackPhase.Active;
        if (t < Startup + Active + Recovery) return AttackPhase.Recovery;
        return AttackPhase.None;
    }
}
