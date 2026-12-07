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
    public const string Inventory = "inventory";
    public const string Interact = "interact";
    public const string QuickSave = "quick_save";
    public const string QuickLoad = "quick_load";
    public const string Journal = "journal";
    public const string Options = "options";
    public const string TrackQuest = "track_quest";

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
        AddKey(Inventory, Key.I);
        AddKey(Interact, Key.E);
        AddKey(QuickSave, Key.F5);
        AddKey(QuickLoad, Key.F9);
        AddKey(Journal, Key.J);
        AddKey(Options, Key.O);
        AddKey(TrackQuest, Key.T);
    }

    private static void AddKey(string action, Key key)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }
}
