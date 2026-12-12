using System;

namespace Game.Core.Shell;

/// <summary>Why the world is frozen. The world is paused while any reason is set (see <see cref="PauseState"/>).</summary>
[Flags]
public enum PauseReason
{
    None = 0,
    /// <summary>The pause menu (Esc), or the settings window opened with O.</summary>
    Menu = 1,
    /// <summary>A conversation is open.</summary>
    Conversation = 2,
}

/// <summary>
/// The set of reasons the game is paused. Several can hold at once and the world only runs when none does, so a
/// conversation ending can't unpause a pause menu, or the other way round. The engine adapter (<c>GamePause</c>) mirrors
/// <see cref="IsPaused"/> into <c>SceneTree.Paused</c>.
/// </summary>
public sealed class PauseState
{
    public PauseReason Reasons { get; private set; }

    public bool IsPaused => Reasons != PauseReason.None;

    public bool Has(PauseReason reason) => (Reasons & reason) != 0;

    /// <summary>Sets or clears one reason (more than one flag at once is fine). Returns true if <see cref="IsPaused"/> changed.</summary>
    public bool Set(PauseReason reason, bool on)
    {
        bool before = IsPaused;
        Reasons = on ? Reasons | reason : Reasons & ~reason;
        return before != IsPaused;
    }

    public void Clear() => Reasons = PauseReason.None;
}
