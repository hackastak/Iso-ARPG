using Game.Core.Shell;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>
/// Freezes and unfreezes the world through <c>SceneTree.Paused</c>, for any number of reasons at once (<see cref="PauseReason"/>:
/// the pause menu, a conversation). The tree is paused while any reason holds. Nodes that must keep running while paused
/// (the pause menu, the dialogue box, the audio director, this game's settings autoload) set <c>ProcessMode = Always</c>;
/// everything else inherits "pausable", so enemies, the player, hunger, camp timers, tweens made by those nodes and physics stop.
/// <para>
/// <c>SceneTree.Paused</c> survives <c>ReloadCurrentScene</c> and scene changes, so whoever sets a reason must clear it in
/// <c>_ExitTree</c>, and the main menu calls <see cref="Reset"/>.
/// </para>
/// </summary>
public static class GamePause
{
    private static readonly PauseState State = new();

    public static bool IsPaused => State.IsPaused;

    public static bool Has(PauseReason reason) => State.Has(reason);

    public static void Set(SceneTree? tree, PauseReason reason, bool on)
    {
        bool changed = State.Set(reason, on);
        if (tree == null) return;
        tree.Paused = State.IsPaused;
        // A hit-stop that was running can't finish while the combat effects node is paused; don't carry its slow clock into the menu.
        if (changed && State.IsPaused) Engine.TimeScale = 1.0;
    }

    /// <summary>Clears every reason and unpauses (the main menu does this, and scene changes that leave a level).</summary>
    public static void Reset(SceneTree? tree)
    {
        State.Clear();
        if (tree != null) tree.Paused = false;
        Engine.TimeScale = 1.0;
    }
}
