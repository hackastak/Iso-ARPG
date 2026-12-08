namespace Game.Core.Pointer;

/// <summary>
/// Decides whether the mouse cursor currently steers attacks. It becomes active when the mouse moves or clicks, and stays
/// active while <see cref="Touch"/> keeps being called (the player calls it on every attack, so standing still and
/// attacking at a parked cursor works) until <see cref="Timeout"/> seconds pass with no mouse activity and no attack.
/// Before the mouse has ever been used (keyboard or gamepad only), it is never active, so attacks follow the facing.
/// <see cref="Timeout"/> 0 means it never lapses once the mouse has been used.
/// </summary>
public sealed class MouseAimTracker
{
    /// <summary>Seconds without mouse movement, clicks or attacks before aim falls back to the facing. 0 = never.</summary>
    public float Timeout { get; set; } = 6f;

    private bool _used;
    private float _idle;

    public bool Active => _used && (Timeout <= 0f || _idle < Timeout);

    /// <summary>Seconds since the last mouse activity or attack.</summary>
    public float IdleSeconds => _used ? _idle : float.PositiveInfinity;

    /// <summary>The mouse moved or clicked.</summary>
    public void Notify()
    {
        _used = true;
        _idle = 0f;
    }

    /// <summary>An attack happened: keeps an already-active mouse aim alive (does nothing if it isn't active).</summary>
    public void Touch()
    {
        if (Active) _idle = 0f;
    }

    public void Tick(float dt)
    {
        if (_used && dt > 0f) _idle += dt;
    }

    /// <summary>Forgets that the mouse was used (e.g. after the window loses focus).</summary>
    public void Reset()
    {
        _used = false;
        _idle = 0f;
    }
}
