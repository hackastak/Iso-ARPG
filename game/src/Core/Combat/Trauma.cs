using System;

namespace Game.Core.Combat;

/// <summary>
/// Trauma-based screen shake (the "Math for Game Programmers: Juicing Your Cameras" approach): hits add trauma
/// (0..1), it decays linearly, and the shake amount is trauma squared so small hits barely move the camera.
/// </summary>
public sealed class Trauma
{
    public float Value { get; private set; }

    /// <summary>Trauma lost per second.</summary>
    public float DecayPerSecond { get; set; }

    public Trauma(float decayPerSecond = 1.5f) => DecayPerSecond = decayPerSecond;

    public void Add(float amount)
    {
        if (amount > 0f) Value = Math.Clamp(Value + amount, 0f, 1f);
    }

    public void Tick(float dt) => Value = MathF.Max(0f, Value - MathF.Max(0f, DecayPerSecond) * dt);

    /// <summary>0..1 shake strength (trauma²).</summary>
    public float Shake => Value * Value;

    public void Clear() => Value = 0f;
}
