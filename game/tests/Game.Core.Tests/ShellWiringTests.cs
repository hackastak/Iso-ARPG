using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core.Shell;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The game shell as shipped (main menu, pause, settings, credits, pausing for conversations), read as text from the scenes, project settings and C# sources, no Godot.</summary>
public class ShellWiringTests
{
    private static string Src(string rel) => RepoFiles.Read(rel);

    // --- start scene and autoloads ---------------------------------------------------------------------------

    [Fact]
    public void TheMainMenu_IsTheStartScene_AndLoadsTheLevel()
    {
        string project = Src("project.godot");
        Assert.Contains("run/main_scene=\"res://scenes/menu/MainMenu.tscn\"", project);
        string scene = Src("scenes/menu/MainMenu.tscn");
        Assert.Contains("res://src/Nodes/Shell/MainMenu.cs", scene);
        Assert.True(File.Exists(RepoFiles.GamePath("src/Nodes/Shell/MainMenu.cs")));
        string scenes = Src("src/Nodes/Shell/GameScenes.cs");
        Assert.Contains("res://scenes/menu/MainMenu.tscn", scenes);
        Assert.Contains("res://scenes/levels/TestLevel.tscn", scenes);
        Assert.True(File.Exists(RepoFiles.GamePath("scenes/levels/TestLevel.tscn")));
    }

    [Fact]
    public void TheSettingsAutoload_IsRegistered_AlongsideTheAudioDirector()
    {
        string project = Src("project.godot");
        Assert.Contains("GameSettings=\"*res://src/Nodes/Shell/GameSettings.cs\"", project);
        Assert.Contains("AudioDirector=\"*res://src/Nodes/Audio/AudioDirector.cs\"", project);
        Assert.Contains("ProcessMode = ProcessModeEnum.Always", Src("src/Nodes/Shell/GameSettings.cs"));
    }

    [Fact]
    public void TheDefaultKeys_MatchProjectGodot_SlotForSlot()
    {
        string project = Src("project.godot");
        foreach (BindableAction a in KeyBindings.Actions)
        {
            Match m = Regex.Match(project, "\\n" + a.Id + "=\\{(.*?)\\n\\}", RegexOptions.Singleline);
            Assert.True(m.Success, a.Id);
            List<int> keys = Regex.Matches(m.Groups[1].Value, "InputEventKey.*?\"physical_keycode\":(\\d+),")
                .Select(x => int.Parse(x.Groups[1].Value)).ToList();
            var expected = new List<int> { a.PrimaryDefault };
            if (a.SecondaryDefault != 0) expected.Add(a.SecondaryDefault);
            Assert.Equal(expected, keys);
        }
    }

    [Fact]
    public void TheReservedKeys_AreWhatTheCodeUses()
    {
        // Esc is ui_cancel, N is the path overlay's raw key; the others are the engine's Key values.
        Assert.Contains("Key.N", Src("src/Nodes/PathProbe.cs"));
        Assert.Equal(78, KeyBindings.KeyN); // Key.N
        Assert.Equal(4194305, KeyBindings.KeyEscape);
        // the shipped bindable actions never include the mouse pointer or the Esc/ui actions
        Assert.DoesNotContain(KeyBindings.Actions, a => a.Id is "pointer_primary" or "ui_cancel");
    }

    // --- pausing -----------------------------------------------------------------------------------------------

    [Fact]
    public void ConversationsPauseTheWorld_AndAlwaysUnpause()
    {
        string c = Src("src/Nodes/Dialogues/DialogueController.cs");
        int start = c.IndexOf("public bool Start(Npc npc)", System.StringComparison.Ordinal);
        int advance = c.IndexOf("public void Advance()", System.StringComparison.Ordinal);
        Assert.Contains("GamePause.Set(GetTree(), PauseReason.Conversation, true)", c[start..advance]);
        int after = c.IndexOf("private void AfterStep()", System.StringComparison.Ordinal);
        int exit = c.IndexOf("public override void _ExitTree()", System.StringComparison.Ordinal);
        Assert.Contains("GamePause.Set(GetTree(), PauseReason.Conversation, false)", c[after..exit]); // when the session ends
        Assert.Contains("GamePause.Set(GetTree(), PauseReason.Conversation, false)", c[exit..]);     // and if the node leaves the tree
    }

    [Fact]
    public void TheNodesThatMustRunWhilePaused_AreSetToAlways()
    {
        Assert.Contains("ProcessMode = ProcessModeEnum.Always", Src("src/Nodes/UI/DialoguePanel.cs"));
        Assert.Contains("ProcessMode = ProcessModeEnum.Always", Src("src/Nodes/Shell/PauseMenu.cs"));
        Assert.Contains("ProcessMode = ProcessModeEnum.Always", Src("src/Nodes/Audio/AudioDirector.cs"));
        Assert.Contains("ProcessMode = ProcessModeEnum.Always", Src("src/Nodes/SaveGame.cs"));
        Assert.Contains("_message.ProcessMode = ProcessModeEnum.Always", Src("src/Nodes/UI/Hud.cs"));
        // the world itself is never "always": enemies, the player and the camp stay pausable
        foreach (string rel in new[] { "src/Nodes/Enemies/Enemy.cs", "src/Nodes/Player.cs", "src/Nodes/Camp/CampController.cs",
                     "src/Nodes/Survival/HungerController.cs", "src/Nodes/Pointer/ClickController.cs", "src/Nodes/PathProbe.cs" })
            Assert.DoesNotContain("ProcessModeEnum.Always", Src(rel));
    }

    [Fact]
    public void ThePauseIsReleasedWhenTheNodesThatSetItLeaveTheTree()
    {
        Assert.Contains("GamePause.Set(GetTree(), PauseReason.Menu, false)", Src("src/Nodes/Shell/PauseMenu.cs"));
        Assert.Contains("GamePause.Reset(GetTree())", Src("src/Nodes/Shell/MainMenu.cs"));
        string pause = Src("src/Nodes/Shell/GamePause.cs");
        Assert.Contains("tree.Paused = State.IsPaused", pause);
        Assert.Contains("Engine.TimeScale = 1.0", pause);
    }

    [Fact]
    public void TheDebugOverlayKey_IsIgnoredInConversationsAndWhilePaused()
    {
        string probe = Src("src/Nodes/PathProbe.cs");
        int input = probe.IndexOf("public override void _UnhandledInput", System.StringComparison.Ordinal);
        int guard = probe.IndexOf("GamePause.IsPaused", input, System.StringComparison.Ordinal);
        int key = probe.IndexOf("PhysicalKeycode: Key.N", input, System.StringComparison.Ordinal);
        Assert.True(guard > input && key > guard, "the guard must come before the N key is read");
        Assert.Contains("DialogueController { IsOpen: true }", probe[input..key]);
    }

    // --- the pause menu and Esc ----------------------------------------------------------------------------------

    [Fact]
    public void ThePauseMenu_IsTheHudsFirstChild_SoTheWindowsTakeEscFirst_AndNoSoundWindowIsLeft()
    {
        string hud = Src("src/Nodes/UI/Hud.cs");
        int pause = hud.IndexOf("AddChild(new PauseMenu())", System.StringComparison.Ordinal);
        int root = hud.IndexOf("AddChild(root);", System.StringComparison.Ordinal);
        Assert.True(pause > 0 && root > pause, "PauseMenu must be added before the HUD's root control");
        Assert.DoesNotContain("AudioOptionsPanel", hud);
        Assert.False(File.Exists(RepoFiles.GamePath("src/Nodes/UI/AudioOptionsPanel.cs")));
        // every window closes itself on Esc (ui_cancel) before the pause menu sees it
        foreach (string rel in new[] { "src/Nodes/UI/InventoryPanel.cs", "src/Nodes/UI/JournalPanel.cs", "src/Nodes/UI/CraftingPanel.cs" })
            Assert.Contains("Visible && @event.IsActionPressed(\"ui_cancel\")", Src(rel));
    }

    [Fact]
    public void ThePauseMenu_HandlesEscAndTheSettingsKey_AndUsesTheSharedRules()
    {
        string pm = Src("src/Nodes/Shell/PauseMenu.cs");
        Assert.Contains("IsActionPressed(\"ui_cancel\")", pm);
        Assert.Contains("IsActionPressed(InputSetup.Options)", pm);
        Assert.Contains("ShellMenus.PauseEntries", pm);
        Assert.Contains("save.Save()", pm); // the same Save as F5, with its refusals
        Assert.Contains("PauseFlow", pm);
        Assert.Contains("GameScenes.MainMenu", pm);
    }

    [Fact]
    public void SaveGame_UsesTheSharedRules_AndDoesNotAnswerF5F9WhileTheMenuIsUp()
    {
        string save = Src("src/Nodes/SaveGame.cs");
        Assert.Contains("SaveRules.Check(", save);
        Assert.DoesNotContain("Can't save while dead", save);
        Assert.Contains("GamePause.Has(PauseReason.Menu)", save);
        Assert.Contains("public static void QueuePending", save);
    }

    // --- the main menu ---------------------------------------------------------------------------------------------

    [Fact]
    public void NewGame_NeverDeletesOrOverwritesTheSave()
    {
        string menu = Src("src/Nodes/Shell/MainMenu.cs");
        Assert.DoesNotContain("DirAccess", menu);
        Assert.DoesNotContain("ModeFlags.Write", menu);
        Assert.DoesNotContain("Remove", menu);
        Assert.Contains("ShellMenus.NewGameNeedsConfirm", menu);
        Assert.Contains("SaveGame.ClearPending()", menu);
        Assert.Contains("SaveGame.QueuePending(data)", menu);
        Assert.Contains("ShellMenus.MainEntries", menu);
    }

    // --- settings --------------------------------------------------------------------------------------------------

    [Fact]
    public void TheSettingsFile_IsNotTheSaveFile_AndEveryWriterKeepsOtherSections()
    {
        Assert.Contains("user://settings.cfg", Src("src/Nodes/Shell/UserSettingsStore.cs"));
        Assert.Contains("user://savegame.json", Src("src/Nodes/SaveGame.cs"));
        Assert.DoesNotContain("savegame", Src("src/Nodes/Shell/GameSettings.cs"));
        Assert.Contains("Read()", Src("src/Nodes/Shell/UserSettingsStore.cs")); // Update re-reads before writing
        Assert.Contains("Path = Game.Nodes.Shell.UserSettingsStore.Path", Src("src/Nodes/Audio/AudioSettingsStore.cs")); // one file for audio, display and keys
    }

    [Fact]
    public void TheSettingsScreen_IsSharedByBothMenus_AndHoldsTheSoundSliders()
    {
        string screen = Src("src/Nodes/Shell/SettingsScreen.cs");
        Assert.Contains("AudioBuses.Master", screen);
        Assert.Contains("AudioBuses.Music", screen);
        Assert.Contains("AudioBuses.Sfx", screen);
        Assert.Contains("KeyBindings.Actions", screen);
        Assert.Contains("DisplaySettings.Modes", screen);
        Assert.Contains("new SettingsScreen()", Src("src/Nodes/Shell/MainMenu.cs"));
        Assert.Contains("new SettingsScreen()", Src("src/Nodes/Shell/PauseMenu.cs"));
    }

    [Fact]
    public void TheHudHint_FollowsTheLiveKeys()
    {
        string hud = Src("src/Nodes/UI/Hud.cs");
        Assert.Contains("KeyLabels.AllOfAction", hud);
        Assert.Contains("GameSettings.Instance.Changed += RefreshHint", hud);
        Assert.Contains("Esc pause", hud);
    }

    // --- credits ---------------------------------------------------------------------------------------------------

    private static (List<(string Text, string Url)> Lines, Tres Main) Credits()
    {
        Tres t = Tres.Read("resources/credits/credits.tres");
        var lines = t.Subs.Values.Where(s => s.ContainsKey("Text"))
            .Select(s => (Tres.Str(s, "Text"), Tres.Str(s, "Url"))).ToList();
        return (lines, t);
    }

    [Fact]
    public void TheCredits_HaveTheRequiredGridwrightLine_AndTheKenneyAndRandomMindLines()
    {
        var (lines, _) = Credits();
        Assert.Contains(("Art by Gridwright", "https://gridwrightstudio.itch.io"), lines);
        Assert.Contains(lines, l => l.Text == "Sound effects by Kenney (kenney.nl)" && l.Url.StartsWith("https://kenney.nl"));
        Assert.Contains(lines, l => l.Text == "Music by RandomMind (opengameart.org)" && l.Url.StartsWith("https://opengameart.org"));
    }

    [Fact]
    public void TheCredits_AreInStepWithCreditsMd()
    {
        string md = RepoFiles.Read("../CREDITS.md");
        var (lines, _) = Credits();
        // every link on the credits screen is a link in CREDITS.md (a prefix such as https://kenney.nl counts)
        foreach ((string text, string url) in lines.Where(l => l.Url.Length > 0))
            Assert.True(md.Contains(url), $"credits link not in CREDITS.md: {text} {url}");
        // every pack or track link in CREDITS.md's asset tables is on the credits screen
        int from = md.IndexOf("## Gridwright", System.StringComparison.Ordinal);
        int to = md.IndexOf("## Candidates", System.StringComparison.Ordinal);
        Assert.True(from >= 0 && to > from);
        var urls = new HashSet<string>();
        foreach (string row in md[from..to].Split('\n').Where(r => r.StartsWith('|')))
            foreach (Match m in Regex.Matches(row, "https://[^\\s|)`]+")) urls.Add(m.Value.TrimEnd('.', ','));
        Assert.True(urls.Count >= 11, $"expected the pack and track links, found {urls.Count}");
        foreach (string url in urls)
            Assert.True(lines.Any(l => l.Url == url), $"CREDITS.md link missing from the credits screen: {url}");
    }

    [Fact]
    public void TheCreditsScreen_IsBuiltFromTheResource()
    {
        string screen = Src("src/Nodes/Shell/CreditsScreen.cs");
        Assert.Contains("CreditsData.DefaultPath", screen);
        Assert.Contains("LinkButton", screen);
        Assert.Contains("res://resources/credits/credits.tres", Src("src/Data/CreditsData.cs"));
        Assert.Contains("new CreditsScreen()", Src("src/Nodes/Shell/MainMenu.cs"));
    }
}
