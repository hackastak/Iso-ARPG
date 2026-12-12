using System;
using System.Collections.Generic;
using Game.Core.Audio;
using Game.Core.Shell;
using Game.Nodes.Audio;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>
/// The pause menu (Esc) and the settings window opened with O. Opening either pauses the world (<see cref="GamePause"/>, reason Menu): this
/// layer and everything under it that is set to the "always" process mode keep running, the rest of the game stands still. Buttons come
/// from <see cref="ShellMenus.PauseEntries"/>: Resume, Settings, Save (the same refusals as F5, see <c>SaveRules</c>), Load, Quit to main menu and
/// Quit. Load, Quit to main menu and Quit ask first, because progress since the last save is lost. The page logic (what Esc and O do
/// from where) is <see cref="PauseFlow"/>.
/// <para>
/// Lives in the <c>Hud</c> as its first child, so Godot offers it an unhandled Esc only after the inventory, journal and crafting windows
/// (and the conversation box) have had their turn: Esc closes those first. Releases its pause when it leaves the tree
/// (<c>SceneTree.Paused</c> outlives a scene reload).
/// </para>
/// </summary>
public partial class PauseMenu : CanvasLayer
{
    private readonly PauseFlow _flow = new();
    private readonly Dictionary<PauseEntry, Button> _buttons = new();
    private Control? _backdrop;
    private PanelContainer? _menuPanel;
    private SettingsScreen? _settings;
    private Label? _status;
    private Control? _confirmRow;
    private Label? _confirmText;
    private Action? _confirmed;

    public bool IsOpen => _flow.IsOpen;

    public override void _Ready()
    {
        Layer = 60;
        ProcessMode = ProcessModeEnum.Always;
        InputSetup.EnsureDefaults();
        Build();
        Show(PausePage.Closed, silent: true);
    }

    public override void _ExitTree() => GamePause.Set(GetTree(), PauseReason.Menu, false);

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Echo: true }) return;
        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            if (_confirmed != null) CancelConfirm();
            else Show(_flow.Escape());
        }
        else if (@event.IsActionPressed(InputSetup.Options))
        {
            GetViewport().SetInputAsHandled();
            CancelConfirm();
            Show(_flow.SettingsKey());
        }
    }

    // --- pages -----------------------------------------------------------------------------------------------------

    private void Show(PausePage page, bool silent = false)
    {
        bool open = page != PausePage.Closed;
        if (_backdrop != null) _backdrop.Visible = open;
        if (_menuPanel != null) _menuPanel.Visible = page == PausePage.Menu;
        if (_settings != null) _settings.Visible = page == PausePage.Settings;
        GamePause.Set(GetTree(), PauseReason.Menu, open);
        if (page == PausePage.Menu) RefreshMenu();
        if (!silent) AudioDirector.Play(CueIds.UiClick);
    }

    private void RefreshMenu()
    {
        bool hasSave = Game.Nodes.SaveGame.HasValidSave();
        foreach ((PauseEntry entry, Button b) in _buttons) b.Disabled = !ShellMenus.Enabled(entry, hasSave);
        CancelConfirm();
        SetStatus("");
        if (_buttons.TryGetValue(PauseEntry.Resume, out Button? resume)) resume.GrabFocus();
    }

    private void SetStatus(string text)
    {
        if (_status != null) _status.Text = text;
    }

    // --- buttons ---------------------------------------------------------------------------------------------------

    private void OnEntry(PauseEntry entry)
    {
        CancelConfirm();
        switch (entry)
        {
            case PauseEntry.Resume:
                Show(_flow.Resume());
                break;
            case PauseEntry.Settings:
                Show(_flow.OpenSettingsFromMenu());
                break;
            case PauseEntry.Save:
                // The same save and the same refusals as F5; its message (saved, or why not) is shown here too.
                Game.Nodes.SaveGame? save = FindSave();
                if (save == null) { SetStatus("There is nothing to save here."); break; }
                save.Save();
                SetStatus(Game.Nodes.UI.Hud.LastMessage);
                RefreshLoadButton();
                break;
            case PauseEntry.Load:
                Ask(ShellMenus.LeaveConfirmText + " Load your save?", () =>
                {
                    Game.Nodes.SaveGame? s = FindSave();
                    if (s == null || !s.Load()) SetStatus(Game.Nodes.UI.Hud.LastMessage);
                });
                break;
            case PauseEntry.QuitToMenu:
                Ask(ShellMenus.LeaveConfirmText + " Quit to the main menu?", () =>
                {
                    GamePause.Reset(GetTree());
                    AudioDirector.Instance?.StopMusic(0.8f); // the director is an autoload: the level's music would play on in the menu
                    GetTree().ChangeSceneToFile(GameScenes.MainMenu);
                });
                break;
            default:
                Ask(ShellMenus.LeaveConfirmText + " Quit the game?", () => GetTree().Quit());
                break;
        }
    }

    private void RefreshLoadButton()
    {
        if (_buttons.TryGetValue(PauseEntry.Load, out Button? load)) load.Disabled = !Game.Nodes.SaveGame.HasValidSave();
    }

    private Game.Nodes.SaveGame? FindSave() => GetTree().GetFirstNodeInGroup(Game.Nodes.SaveGame.Group) as Game.Nodes.SaveGame;

    private void Ask(string text, Action onYes)
    {
        _confirmed = onYes;
        if (_confirmText != null) _confirmText.Text = text;
        if (_confirmRow != null) _confirmRow.Visible = true;
    }

    private void CancelConfirm()
    {
        _confirmed = null;
        if (_confirmRow != null) _confirmRow.Visible = false;
    }

    private void Confirm()
    {
        Action? act = _confirmed;
        CancelConfirm();
        act?.Invoke();
    }

    // --- building --------------------------------------------------------------------------------------------------

    private void Build()
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        // Dims the game and takes the mouse so clicks can't reach it.
        _backdrop = new ColorRect { Color = new Color(0f, 0f, 0f, 0.6f), MouseFilter = Control.MouseFilterEnum.Stop };
        _backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_backdrop);

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(center);

        _menuPanel = new PanelContainer();
        _menuPanel.AddThemeStyleboxOverride("panel", MenuUi.PanelStyle());
        center.AddChild(_menuPanel);
        VBoxContainer col = MenuUi.MakeColumn(8);
        _menuPanel.AddChild(col);
        col.AddChild(MenuUi.MakeLabel("Paused", 22, MenuUi.Gold));
        foreach (PauseEntry entry in ShellMenus.PauseEntries)
        {
            PauseEntry e = entry;
            Button b = MenuUi.MakeButton(ShellMenus.Label(entry), () => OnEntry(e));
            col.AddChild(b);
            _buttons[entry] = b;
        }
        _status = MenuUi.MakeLabel("", 12, MenuUi.Dim, wrap: true);
        _status.CustomMinimumSize = new Vector2(240, 0);
        col.AddChild(_status);

        var row = new VBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        _confirmText = MenuUi.MakeLabel("", 12, MenuUi.Warn, wrap: true);
        _confirmText.CustomMinimumSize = new Vector2(240, 0);
        row.AddChild(_confirmText);
        var yesNo = new HBoxContainer();
        yesNo.AddThemeConstantOverride("separation", 8);
        yesNo.AddChild(MenuUi.MakeButton("Yes", Confirm, 110f));
        yesNo.AddChild(MenuUi.MakeButton("No", CancelConfirm, 110f));
        row.AddChild(yesNo);
        row.Visible = false;
        _confirmRow = row;
        col.AddChild(row);
        col.AddChild(MenuUi.MakeLabel("Esc: resume", 11, MenuUi.Dim));

        _settings = new SettingsScreen();
        _settings.BackPressed += () => Show(_flow.Escape());
        center.AddChild(_settings);
    }
}
