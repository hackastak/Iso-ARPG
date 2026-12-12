using System.Collections.Generic;
using Game.Core.Shell;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>The text for keys and actions, from the live input map (so messages and hints follow the player's rebinding).</summary>
public static class KeyLabels
{
    /// <summary>The text of a physical keycode ("W", "Space", "F5", "Up"); "-" for none.</summary>
    public static string OfKey(int physicalKey)
    {
        if (physicalKey <= 0) return "-";
        var physical = (Key)physicalKey;
        Key label = DisplayServer.KeyboardGetKeycodeFromPhysical(physical);
        string text = OS.GetKeycodeString(label == Key.None ? physical : label);
        return string.IsNullOrEmpty(text) ? physical.ToString() : text;
    }

    /// <summary>The first key bound to an action in the input map, as text ("?" if none).</summary>
    public static string OfAction(string action)
    {
        if (!InputMap.HasAction(action)) return "?";
        foreach (InputEvent e in InputMap.ActionGetEvents(action))
            if (e is InputEventKey k) return OfKey((int)(k.PhysicalKeycode != Key.None ? k.PhysicalKeycode : k.Keycode));
        return "?";
    }

    /// <summary>The keys bound to an action, primary first ("W / Up").</summary>
    public static string AllOfAction(string action)
    {
        var parts = new List<string>();
        if (InputMap.HasAction(action))
            foreach (InputEvent e in InputMap.ActionGetEvents(action))
                if (e is InputEventKey k) parts.Add(OfKey((int)(k.PhysicalKeycode != Key.None ? k.PhysicalKeycode : k.Keycode)));
        return parts.Count == 0 ? "?" : string.Join(" / ", parts);
    }
}
