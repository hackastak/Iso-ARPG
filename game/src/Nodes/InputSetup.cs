using Godot;

namespace Game.Nodes;

/// <summary>
/// Input actions used by the game. They are defined in project.godot; this adds any that are missing at runtime,
/// so the game still works if project.godot is overwritten by an editor that had the old settings in memory.
/// </summary>
public static class InputSetup
{
    public const string Attack = "attack";
    public const string Restart = "restart";

    public static void EnsureDefaults()
    {
        if (!InputMap.HasAction(Attack))
        {
            InputMap.AddAction(Attack);
            InputMap.ActionAddEvent(Attack, new InputEventMouseButton { ButtonIndex = MouseButton.Left });
            InputMap.ActionAddEvent(Attack, new InputEventKey { PhysicalKeycode = Key.Space });
        }
        if (!InputMap.HasAction(Restart))
        {
            InputMap.AddAction(Restart);
            InputMap.ActionAddEvent(Restart, new InputEventKey { PhysicalKeycode = Key.R });
        }
    }
}
