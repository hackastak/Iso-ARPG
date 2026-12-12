using System;
using Game.Core.Shell;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>
/// Autoload (project.godot) that owns the player's display options and key bindings: it loads them from
/// <c>user://settings.cfg</c> before the first scene, applies them (window mode and vsync to the <see cref="DisplayServer"/>, keys to the
/// <see cref="InputMap"/>), and saves a change at once. Volumes stay with the <c>AudioDirector</c>. Runs while the game is paused so
/// the settings screen works from the pause menu. See docs/game-shell.md.
/// </summary>
public partial class GameSettings : Node
{
    public static GameSettings? Instance { get; private set; }

    public DisplaySettings Display { get; private set; } = DisplaySettings.Default;
    public KeyBindings Bindings { get; private set; } = KeyBindings.Defaults();

    /// <summary>Raised after the display options or the key bindings changed (the HUD's controls hint refreshes).</summary>
    public event Action? Changed;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public override void _Ready()
    {
        InputSetup.EnsureDefaults(); // the actions exist before bindings are put onto them
        Game.Core.Audio.SettingsFile file = UserSettingsStore.Read();
        Display = DisplaySettings.Read(file);
        Bindings = KeyBindings.Read(file);
        ApplyDisplay();
        ApplyBindings();
    }

    public void SetDisplay(DisplaySettings display)
    {
        Display = display;
        ApplyDisplay();
        UserSettingsStore.Update(Display.Write);
        Changed?.Invoke();
    }

    /// <summary>Binds a key (see <see cref="KeyBindings.Bind"/>), applies it to the input map and saves.</summary>
    public BindResult Rebind(string action, int slot, int physicalKey)
    {
        BindResult r = Bindings.Bind(action, slot, physicalKey);
        if (r.Status is BindStatus.Bound or BindStatus.Swapped) BindingsChanged();
        return r;
    }

    public bool ClearBinding(string action, int slot)
    {
        bool changed = Bindings.Clear(action, slot);
        if (changed) BindingsChanged();
        return changed;
    }

    public void ResetBindings()
    {
        Bindings.ResetAll();
        BindingsChanged();
    }

    private void BindingsChanged()
    {
        ApplyBindings();
        UserSettingsStore.Update(Bindings.Write);
        Changed?.Invoke();
    }

    /// <summary>Puts the bindings onto the input map: each action's key events are replaced (mouse events and other kinds stay).</summary>
    private void ApplyBindings()
    {
        foreach (BindableAction a in KeyBindings.Actions)
        {
            if (!InputMap.HasAction(a.Id)) InputMap.AddAction(a.Id);
            foreach (InputEvent e in InputMap.ActionGetEvents(a.Id))
                if (e is InputEventKey) InputMap.ActionEraseEvent(a.Id, e);
            foreach (int key in Bindings.KeysOf(a.Id))
                InputMap.ActionAddEvent(a.Id, new InputEventKey { PhysicalKeycode = (Key)key });
        }
    }

    private void ApplyDisplay()
    {
        switch (Display.Mode)
        {
            case WindowModeKind.Fullscreen:
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                break;
            case WindowModeKind.Borderless:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, true);
                break;
            default:
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                break;
        }
        DisplayServer.WindowSetVsyncMode(Display.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
    }
}
