using System;

namespace Game.Core.Combat;

/// <summary>A simple countdown. <see cref="Ready"/> once <see cref="Remaining"/> reaches 0.</summary>
public sealed class Cooldown
{
    public float Duration { get; set; }
    public float Remaining { get; private set; }
    public bool Ready => Remaining <= 0f;

    public Cooldown(float duration) => Duration = MathF.Max(0f, duration);

    /// <summary>Starts the cooldown if ready. Returns false (and does nothing) if still cooling down.</summary>
    public bool TryTrigger()
    {
        if (!Ready) return false;
        Remaining = Duration;
        return true;
    }

    public void Tick(float dt)
    {
        if (Remaining > 0f) Remaining = MathF.Max(0f, Remaining - dt);
    }

    public void Clear() => Remaining = 0f;
}
