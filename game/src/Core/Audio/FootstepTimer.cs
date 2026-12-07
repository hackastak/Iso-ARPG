using System;

namespace Game.Core.Audio;

/// <summary>
/// Decides when a walking character's foot lands: a step every <see cref="Stride"/> pixels travelled while moving faster
/// than <see cref="MinSpeed"/>. Stopping primes it so the first step after starting to walk comes after half a stride
/// (no dead silence, no double step). Distance-based, so it follows speed changes (slows, knockback, equipment).
/// </summary>
public sealed class FootstepTimer
{
    /// <summary>Screen pixels between steps.</summary>
    public float Stride { get; set; }

    /// <summary>Below this speed (px/s) the character counts as standing.</summary>
    public float MinSpeed { get; set; }

    private float _travelled;

    public FootstepTimer(float stride = 54f, float minSpeed = 30f)
    {
        Stride = MathF.Max(1f, stride);
        MinSpeed = MathF.Max(0f, minSpeed);
        _travelled = Stride * 0.5f;
    }

    /// <summary>Advances by one tick at <paramref name="speed"/> px/s; true if a step sounds now.</summary>
    public bool Update(float speed, float dt)
    {
        if (speed < MinSpeed || dt <= 0f)
        {
            _travelled = Stride * 0.5f;
            return false;
        }
        _travelled += speed * dt;
        if (_travelled < Stride) return false;
        _travelled -= Stride;
        if (_travelled > Stride) _travelled = 0f; // a huge dt never means several steps at once
        return true;
    }

    public void Reset() => _travelled = Stride * 0.5f;
}
