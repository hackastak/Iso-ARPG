using Game.Core.Audio;

namespace Game.Core.Shell;

/// <summary>How the game window is shown.</summary>
public enum WindowModeKind
{
    Windowed = 0,
    Fullscreen = 1,
    /// <summary>A window without a border or title bar.</summary>
    Borderless = 2,
}

/// <summary>The player's display options: window mode and vertical sync. Stored in the settings file's [display] section, never in a save.</summary>
public sealed record DisplaySettings(WindowModeKind Mode, bool VSync)
{
    public const string Section = "display";

    public static DisplaySettings Default { get; } = new(WindowModeKind.Windowed, true);

    public static readonly WindowModeKind[] Modes = { WindowModeKind.Windowed, WindowModeKind.Fullscreen, WindowModeKind.Borderless };

    public static string Label(WindowModeKind mode) => mode switch
    {
        WindowModeKind.Fullscreen => "Fullscreen",
        WindowModeKind.Borderless => "Borderless window",
        _ => "Windowed",
    };

    /// <summary>The id written to the file.</summary>
    public static string Id(WindowModeKind mode) => mode switch
    {
        WindowModeKind.Fullscreen => "fullscreen",
        WindowModeKind.Borderless => "borderless",
        _ => "windowed",
    };

    public static WindowModeKind ParseMode(string? id, WindowModeKind fallback) => id switch
    {
        "windowed" => WindowModeKind.Windowed,
        "fullscreen" => WindowModeKind.Fullscreen,
        "borderless" => WindowModeKind.Borderless,
        _ => fallback,
    };

    public static DisplaySettings Read(SettingsFile file) => new(
        ParseMode(file.GetString(Section, "window_mode", Id(Default.Mode)), Default.Mode),
        file.GetBool(Section, "vsync", Default.VSync));

    public void Write(SettingsFile file)
    {
        file.SetString(Section, "window_mode", Id(Mode));
        file.SetBool(Section, "vsync", VSync);
    }
}
