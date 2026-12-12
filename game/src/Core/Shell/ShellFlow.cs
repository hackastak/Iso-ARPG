using System.Collections.Generic;

namespace Game.Core.Shell;

/// <summary>The entries of the main menu, in order.</summary>
public enum MainMenuEntry { NewGame, Continue, Settings, Credits, Quit }

/// <summary>The entries of the pause menu, in order.</summary>
public enum PauseEntry { Resume, Settings, Save, Load, QuitToMenu, Quit }

/// <summary>What the menus show and which entries work. The buttons are built from these lists, so the order and the labels are tested here.</summary>
public static class ShellMenus
{
    public static readonly IReadOnlyList<MainMenuEntry> MainEntries = new[]
    {
        MainMenuEntry.NewGame, MainMenuEntry.Continue, MainMenuEntry.Settings, MainMenuEntry.Credits, MainMenuEntry.Quit,
    };

    public static readonly IReadOnlyList<PauseEntry> PauseEntries = new[]
    {
        PauseEntry.Resume, PauseEntry.Settings, PauseEntry.Save, PauseEntry.Load, PauseEntry.QuitToMenu, PauseEntry.Quit,
    };

    public static string Label(MainMenuEntry e) => e switch
    {
        MainMenuEntry.NewGame => "New game",
        MainMenuEntry.Continue => "Continue",
        MainMenuEntry.Settings => "Settings",
        MainMenuEntry.Credits => "Credits",
        _ => "Quit",
    };

    public static string Label(PauseEntry e) => e switch
    {
        PauseEntry.Resume => "Resume",
        PauseEntry.Settings => "Settings",
        PauseEntry.Save => "Save",
        PauseEntry.Load => "Load",
        PauseEntry.QuitToMenu => "Quit to main menu",
        _ => "Quit",
    };

    /// <summary>Continue needs a save that reads; everything else always works.</summary>
    public static bool Enabled(MainMenuEntry e, bool hasValidSave) => e != MainMenuEntry.Continue || hasValidSave;

    /// <summary>Load needs a save that reads. Save's own refusals (dead, travelling) are <see cref="SaveRules"/>, reported when it is pressed.</summary>
    public static bool Enabled(PauseEntry e, bool hasValidSave) => e != PauseEntry.Load || hasValidSave;

    /// <summary>
    /// New game never touches the save file: the old save stays until the player saves (F5, resting at a camp or the pause menu's
    /// Save), which overwrites it. When a save exists the player is asked first, because that later save would replace it.
    /// </summary>
    public static bool NewGameNeedsConfirm(bool saveFileExists) => saveFileExists;

    public const string NewGameConfirmText =
        "Start a new game? Your saved game is kept until you save in the new one (F5, resting at a camp or the pause menu), which replaces it.";

    public const string LeaveConfirmText = "Progress since your last save is lost.";
}

/// <summary>The pages of the in-game pause overlay.</summary>
public enum PausePage { Closed, Menu, Settings }

/// <summary>
/// Which page of the pause overlay is up, and where Esc and O go from there. Esc opens the menu (after any open window has
/// taken it), closes it again, and steps back out of Settings: to the menu when Settings came from the menu's button, or
/// straight back to the game when it was opened with O.
/// </summary>
public sealed class PauseFlow
{
    public PausePage Page { get; private set; } = PausePage.Closed;

    /// <summary>True when the settings window was opened with its own key (O) rather than from the pause menu.</summary>
    public bool SettingsFromHotkey { get; private set; }

    public bool IsOpen => Page != PausePage.Closed;

    /// <summary>Esc: Closed opens the menu, the menu resumes, Settings goes back one step.</summary>
    public PausePage Escape()
    {
        Page = Page switch
        {
            PausePage.Closed => PausePage.Menu,
            PausePage.Menu => PausePage.Closed,
            _ => SettingsFromHotkey ? PausePage.Closed : PausePage.Menu,
        };
        SettingsFromHotkey = false;
        return Page;
    }

    /// <summary>O: opens Settings directly (from the game), or from the menu; pressed again inside Settings it closes it like Esc.</summary>
    public PausePage SettingsKey()
    {
        if (Page == PausePage.Settings) return Escape();
        SettingsFromHotkey = Page == PausePage.Closed;
        Page = PausePage.Settings;
        return Page;
    }

    /// <summary>The menu's Settings button.</summary>
    public PausePage OpenSettingsFromMenu()
    {
        Page = PausePage.Settings;
        SettingsFromHotkey = false;
        return Page;
    }

    public PausePage Resume()
    {
        Page = PausePage.Closed;
        SettingsFromHotkey = false;
        return Page;
    }
}

/// <summary>The pages of the main menu.</summary>
public enum MainPage { Menu, Settings, Credits, ConfirmNewGame }

/// <summary>Which page of the main menu is up; Esc always goes back to the menu.</summary>
public sealed class MainMenuFlow
{
    public MainPage Page { get; private set; } = MainPage.Menu;

    public void Go(MainPage page) => Page = page;

    /// <summary>Esc / Back. Returns false if already on the menu (nothing to go back to).</summary>
    public bool Back()
    {
        if (Page == MainPage.Menu) return false;
        Page = MainPage.Menu;
        return true;
    }
}
