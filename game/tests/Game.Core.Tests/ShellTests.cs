using System.Collections.Generic;
using System.Linq;
using Game.Core.Audio;
using Game.Core.Shell;
using Xunit;

namespace Game.Core.Tests;

/// <summary>The game shell's engine-free logic: pause reasons, save rules, menu entries and flow, key bindings, display options and the shared settings file.</summary>
public class ShellTests
{
    // --- pause reasons -----------------------------------------------------------------------------------------

    [Fact]
    public void PauseState_StaysPausedUntilEveryReasonIsGone()
    {
        var p = new PauseState();
        Assert.False(p.IsPaused);
        Assert.True(p.Set(PauseReason.Conversation, true));
        Assert.False(p.Set(PauseReason.Menu, true));   // already paused: no change
        Assert.False(p.Set(PauseReason.Conversation, false));
        Assert.True(p.IsPaused);                       // the menu still holds
        Assert.True(p.Has(PauseReason.Menu));
        Assert.True(p.Set(PauseReason.Menu, false));
        Assert.False(p.IsPaused);
    }

    [Fact]
    public void PauseState_ClearReleasesEverything_AndSettingTwiceIsHarmless()
    {
        var p = new PauseState();
        p.Set(PauseReason.Menu, true);
        p.Set(PauseReason.Menu, true);
        p.Set(PauseReason.Conversation, true);
        p.Clear();
        Assert.False(p.IsPaused);
        Assert.False(p.Set(PauseReason.Menu, false));
    }

    // --- save rules --------------------------------------------------------------------------------------------

    [Fact]
    public void SaveRules_RefuseInThisOrder_AndSayWhy()
    {
        Assert.Equal(SaveBlock.None, SaveRules.Check(false, false, false));
        Assert.Equal(SaveBlock.Dead, SaveRules.Check(true, true, true));
        Assert.Equal(SaveBlock.Travelling, SaveRules.Check(false, true, true));
        Assert.Equal(SaveBlock.Conversation, SaveRules.Check(false, false, true));
        Assert.Equal("Can't save while dead", SaveRules.Message(SaveBlock.Dead));
        Assert.Equal("Can't save while travelling", SaveRules.Message(SaveBlock.Travelling));
        Assert.Equal("Can't save during a conversation", SaveRules.Message(SaveBlock.Conversation));
        Assert.Equal("", SaveRules.Message(SaveBlock.None));
    }

    // --- menus -------------------------------------------------------------------------------------------------

    [Fact]
    public void TheMenus_ListTheirEntriesInOrder()
    {
        Assert.Equal(new[] { "New game", "Continue", "Settings", "Credits", "Quit" }, ShellMenus.MainEntries.Select(ShellMenus.Label));
        Assert.Equal(new[] { "Resume", "Settings", "Save", "Load", "Quit to main menu", "Quit" }, ShellMenus.PauseEntries.Select(ShellMenus.Label));
    }

    [Fact]
    public void ContinueAndLoad_NeedAReadableSave_EverythingElseAlwaysWorks()
    {
        foreach (MainMenuEntry e in ShellMenus.MainEntries)
            Assert.Equal(e != MainMenuEntry.Continue, ShellMenus.Enabled(e, hasValidSave: false));
        foreach (MainMenuEntry e in ShellMenus.MainEntries) Assert.True(ShellMenus.Enabled(e, true));
        foreach (PauseEntry e in ShellMenus.PauseEntries)
            Assert.Equal(e != PauseEntry.Load, ShellMenus.Enabled(e, hasValidSave: false));
        foreach (PauseEntry e in ShellMenus.PauseEntries) Assert.True(ShellMenus.Enabled(e, true));
    }

    [Fact]
    public void NewGame_AsksOnlyWhenASaveWouldBeAtRisk()
    {
        Assert.True(ShellMenus.NewGameNeedsConfirm(true));
        Assert.False(ShellMenus.NewGameNeedsConfirm(false));
        Assert.Contains("kept", ShellMenus.NewGameConfirmText); // says the old save is not deleted
    }

    [Fact]
    public void PauseFlow_EscOpensTheMenu_ClosesIt_AndStepsBackOutOfSettings()
    {
        var f = new PauseFlow();
        Assert.False(f.IsOpen);
        Assert.Equal(PausePage.Menu, f.Escape());
        Assert.Equal(PausePage.Settings, f.OpenSettingsFromMenu());
        Assert.Equal(PausePage.Menu, f.Escape());   // back to the menu, not the game
        Assert.Equal(PausePage.Closed, f.Escape());
        Assert.False(f.IsOpen);
    }

    [Fact]
    public void PauseFlow_OpenedWithTheSettingsKey_EscReturnsStraightToTheGame()
    {
        var f = new PauseFlow();
        Assert.Equal(PausePage.Settings, f.SettingsKey());
        Assert.True(f.SettingsFromHotkey);
        Assert.Equal(PausePage.Closed, f.Escape());
        Assert.Equal(PausePage.Settings, f.SettingsKey());
        Assert.Equal(PausePage.Closed, f.SettingsKey()); // the key again closes it
        Assert.False(f.SettingsFromHotkey);
    }

    [Fact]
    public void PauseFlow_TheSettingsKeyInTheMenuOpensSettings_ThatEscLeavesToTheMenu()
    {
        var f = new PauseFlow();
        f.Escape();
        Assert.Equal(PausePage.Settings, f.SettingsKey());
        Assert.False(f.SettingsFromHotkey);
        Assert.Equal(PausePage.Menu, f.Escape());
        Assert.Equal(PausePage.Closed, f.Resume());
    }

    [Fact]
    public void MainMenuFlow_BackAlwaysReturnsToTheMenu()
    {
        var f = new MainMenuFlow();
        Assert.False(f.Back());
        f.Go(MainPage.Credits);
        Assert.True(f.Back());
        Assert.Equal(MainPage.Menu, f.Page);
        f.Go(MainPage.ConfirmNewGame);
        Assert.True(f.Back());
        Assert.False(f.Back());
    }

    // --- key bindings ------------------------------------------------------------------------------------------

    [Fact]
    public void KeyBindings_StartAsTheDefaults()
    {
        KeyBindings k = KeyBindings.Defaults();
        Assert.True(k.IsDefault);
        Assert.Equal(87, k.Get("move_up", 0));
        Assert.Equal(4194320, k.Get("move_up", 1)); // Up
        Assert.Equal(32, k.Get("attack", 0));
        Assert.Equal(0, k.Get("attack", 1));
        Assert.Equal(new[] { 87, 4194320 }, k.KeysOf("move_up"));
        Assert.Equal(new[] { 72 }, k.KeysOf("rest"));
        Assert.Empty(k.KeysOf("nope"));
    }

    [Fact]
    public void KeyBindings_DefaultsHaveNoDuplicateAndNoReservedKey()
    {
        var all = KeyBindings.Actions.SelectMany(a => new[] { a.PrimaryDefault, a.SecondaryDefault }).Where(x => x != 0).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.DoesNotContain(all, KeyBindings.IsReserved);
        Assert.All(KeyBindings.Actions, a => Assert.NotEqual(0, a.PrimaryDefault));
        Assert.Equal(KeyBindings.Actions.Count, KeyBindings.Actions.Select(a => a.Id).Distinct().Count());
    }

    [Fact]
    public void Bind_AFreeKey_JustBinds()
    {
        KeyBindings k = KeyBindings.Defaults();
        BindResult r = k.Bind("interact", 0, 88); // X
        Assert.Equal(BindStatus.Bound, r.Status);
        Assert.Equal(88, k.Get("interact", 0));
        Assert.Null(k.UsedBy(69));
        Assert.Equal(("interact", 0), k.UsedBy(88));
        Assert.False(k.IsDefault);
        Assert.Equal(BindStatus.Unchanged, k.Bind("interact", 0, 88).Status);
    }

    [Fact]
    public void Bind_AKeyUsedElsewhere_SwapsWithThatSlot()
    {
        KeyBindings k = KeyBindings.Defaults();
        BindResult r = k.Bind("inventory", 0, 74); // J, the journal's key
        Assert.Equal(BindStatus.Swapped, r.Status);
        Assert.Equal("journal", r.Other);
        Assert.Equal(74, k.Get("inventory", 0));
        Assert.Equal(73, k.Get("journal", 0)); // the journal took the inventory's old key
    }

    [Fact]
    public void Bind_ASecondKey_CanBeAddedAndCleared_ButNotThePrimary()
    {
        KeyBindings k = KeyBindings.Defaults();
        Assert.Equal(BindStatus.Bound, k.Bind("attack", 1, 4194326 + 100).Status);
        Assert.Equal(2, k.KeysOf("attack").Count);
        Assert.True(k.Clear("attack", 1));
        Assert.False(k.Clear("attack", 1));
        Assert.False(k.Clear("attack", 0));
        Assert.Equal(32, k.Get("attack", 0));
    }

    [Fact]
    public void Bind_TakingAnotherActionsPrimaryIntoAnEmptySlot_IsRefused()
    {
        KeyBindings k = KeyBindings.Defaults();
        // attack's slot 1 is empty: using inventory's primary (I) there would leave the inventory with no key.
        BindResult r = k.Bind("attack", 1, 73);
        Assert.Equal(BindStatus.WouldLeaveUnbound, r.Status);
        Assert.Equal("inventory", r.Other);
        Assert.Equal(73, k.Get("inventory", 0));
        Assert.Equal(0, k.Get("attack", 1));
    }

    [Fact]
    public void Bind_TakingAnotherActionsSecondaryIntoAnEmptySlot_MovesIt()
    {
        KeyBindings k = KeyBindings.Defaults();
        // the Up arrow is move_up's second key; attack's second slot is empty, so move_up's second slot just empties.
        Assert.Equal(BindStatus.Swapped, k.Bind("attack", 1, 4194320).Status);
        Assert.Equal(0, k.Get("move_up", 1));
        Assert.Equal(4194320, k.Get("attack", 1));
        Assert.Equal(87, k.Get("move_up", 0));
    }

    [Theory]
    [InlineData(KeyBindings.KeyEscape)]
    [InlineData(KeyBindings.KeyEnter)]
    [InlineData(KeyBindings.KeyKpEnter)]
    [InlineData(KeyBindings.KeyDelete)]
    [InlineData(KeyBindings.KeyBackspace)]
    [InlineData(KeyBindings.KeyN)]
    [InlineData(KeyBindings.KeyShift)]
    [InlineData(KeyBindings.KeyCtrl)]
    [InlineData(KeyBindings.KeyAlt)]
    [InlineData(KeyBindings.KeyMeta)]
    public void Bind_RefusesTheReservedKeys(int key)
    {
        KeyBindings k = KeyBindings.Defaults();
        Assert.Equal(BindStatus.Reserved, k.Bind("interact", 0, key).Status);
        Assert.True(k.IsDefault);
    }

    [Fact]
    public void Bind_RefusesNonsense()
    {
        KeyBindings k = KeyBindings.Defaults();
        Assert.Equal(BindStatus.Invalid, k.Bind("nope", 0, 88).Status);
        Assert.Equal(BindStatus.Invalid, k.Bind("interact", 2, 88).Status);
        Assert.Equal(BindStatus.Invalid, k.Bind("interact", -1, 88).Status);
        Assert.Equal(BindStatus.Invalid, k.Bind("interact", 0, 0).Status);
        Assert.True(k.IsDefault);
    }

    [Fact]
    public void KeyBindings_RoundTripThroughTheSettingsFile()
    {
        KeyBindings k = KeyBindings.Defaults();
        k.Bind("interact", 0, 88);
        k.Bind("attack", 1, 4194336 + 50);
        k.Clear("move_up", 1);
        var file = new SettingsFile();
        k.Write(file);
        KeyBindings back = KeyBindings.Read(SettingsFile.Parse(file.Serialize()));
        foreach (BindableAction a in KeyBindings.Actions)
            for (int s = 0; s < KeyBindings.Slots; s++)
                Assert.Equal(k.Get(a.Id, s), back.Get(a.Id, s));
        Assert.Contains("interact=\"88,0\"", file.Serialize());
    }

    [Fact]
    public void KeyBindings_ReadKeepsDefaultsForMissingActions()
    {
        KeyBindings k = KeyBindings.Read(SettingsFile.Parse("[input]\ninteract=\"88,0\"\nunknown_action=\"5\"\n"));
        Assert.Equal(88, k.Get("interact", 0));
        Assert.Equal(87, k.Get("move_up", 0));
        Assert.Null(k.UsedBy(69)); // E is free now
    }

    [Theory]
    [InlineData("[input]\ninteract=\"88,88\"\n")]            // a key twice in one action
    [InlineData("[input]\ninteract=\"73\"\n")]               // I is the inventory's key
    [InlineData("[input]\ninteract=\"0,88\"\n")]             // no primary key
    [InlineData("[input]\ninteract=\"4194305\"\n")]          // Esc is reserved
    [InlineData("[input]\ninteract=\"x\"\n")]                // not a number
    [InlineData("[input]\ninteract=\"1,2,3\"\n")]            // too many slots
    [InlineData("[input]\ninteract=\"-5\"\n")]
    public void KeyBindings_ANonsenseFile_FallsBackToTheDefaults(string text)
        => Assert.True(KeyBindings.Read(SettingsFile.Parse(text)).IsDefault);

    [Fact]
    public void KeyBindings_MissingOrEmptyFile_IsTheDefaults()
    {
        Assert.True(KeyBindings.Read(SettingsFile.Parse(null)).IsDefault);
        Assert.True(KeyBindings.Read(SettingsFile.Parse("")).IsDefault);
        Assert.True(KeyBindings.Read(SettingsFile.Parse("[audio]\nmaster=0.5\n")).IsDefault);
    }

    [Fact]
    public void KeyBindings_ResetAndClone()
    {
        KeyBindings k = KeyBindings.Defaults();
        k.Bind("interact", 0, 88);
        KeyBindings copy = k.Clone();
        k.ResetAction("interact");
        Assert.True(k.IsDefault);
        Assert.Equal(88, copy.Get("interact", 0));
        copy.ResetAll();
        Assert.True(copy.IsDefault);
        Assert.True(copy.IsActionDefault("interact"));
    }

    // --- display -----------------------------------------------------------------------------------------------

    [Fact]
    public void DisplaySettings_DefaultToWindowedWithVsync_AndRoundTrip()
    {
        Assert.Equal(new DisplaySettings(WindowModeKind.Windowed, true), DisplaySettings.Read(SettingsFile.Parse(null)));
        foreach (WindowModeKind m in DisplaySettings.Modes)
            foreach (bool v in new[] { true, false })
            {
                var file = new SettingsFile();
                new DisplaySettings(m, v).Write(file);
                Assert.Equal(new DisplaySettings(m, v), DisplaySettings.Read(SettingsFile.Parse(file.Serialize())));
            }
    }

    [Fact]
    public void DisplaySettings_UnknownValuesFallBack()
    {
        DisplaySettings d = DisplaySettings.Read(SettingsFile.Parse("[display]\nwindow_mode=\"sideways\"\nvsync=maybe\n"));
        Assert.Equal(DisplaySettings.Default, d);
        Assert.Equal(WindowModeKind.Fullscreen, DisplaySettings.Read(SettingsFile.Parse("[display]\nwindow_mode=\"fullscreen\"\n")).Mode);
        Assert.Equal(3, DisplaySettings.Modes.Length);
        Assert.All(DisplaySettings.Modes, m => Assert.NotEmpty(DisplaySettings.Label(m)));
    }

    // --- the shared settings file ------------------------------------------------------------------------------

    [Fact]
    public void SettingsFile_StoresStringsIntsAndBools()
    {
        var f = new SettingsFile();
        f.SetString("s", "name", "he said \"hi\" \\ ok");
        f.SetInt("s", "n", -42);
        f.SetBool("s", "yes", true);
        f.SetBool("s", "no", false);
        SettingsFile back = SettingsFile.Parse(f.Serialize());
        Assert.Equal("he said \"hi\" \\ ok", back.GetString("s", "name", "?"));
        Assert.Equal(-42, back.GetInt("s", "n", 0));
        Assert.True(back.GetBool("s", "yes", false));
        Assert.False(back.GetBool("s", "no", true));
        Assert.Equal("fb", back.GetString("s", "missing", "fb"));
        Assert.Equal(7, back.GetInt("s", "name", 7));
        Assert.True(back.GetBool("s", "n", true));
    }

    [Fact]
    public void SettingsFile_AudioDisplayAndInputShareOneFileWithoutClobbering()
    {
        // Each system re-reads the file and writes only its own section, the way UserSettingsStore.Update does.
        SettingsFile file = SettingsFile.Parse("");
        new AudioSettings(0.1f, 0.2f, 0.3f).Write(file);
        file = SettingsFile.Parse(file.Serialize());
        new DisplaySettings(WindowModeKind.Borderless, false).Write(file);
        file = SettingsFile.Parse(file.Serialize());
        KeyBindings k = KeyBindings.Defaults();
        k.Bind("interact", 0, 88);
        k.Write(file);
        file = SettingsFile.Parse(file.Serialize());
        new AudioSettings(0.9f, 0.2f, 0.3f).Write(file); // a later volume change

        SettingsFile final = SettingsFile.Parse(file.Serialize());
        Assert.Equal(0.9f, AudioSettings.Read(final).Master, 3);
        Assert.Equal(new DisplaySettings(WindowModeKind.Borderless, false), DisplaySettings.Read(final));
        Assert.Equal(88, KeyBindings.Read(final).Get("interact", 0));
    }
}
