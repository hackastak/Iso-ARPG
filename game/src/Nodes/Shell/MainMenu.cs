using System.Collections.Generic;
using Game.Core.Save;
using Game.Core.Shell;
using Game.Nodes.Audio;
using Godot;

namespace Game.Nodes.Shell;

/// <summary>
/// The main menu, the project's start scene (scenes/menu/MainMenu.tscn). Built in code. Buttons come from <see cref="ShellMenus.MainEntries"/>:
/// <list type="bullet">
/// <item><b>New game</b> loads the level fresh. It never touches the save file: the old save stays until the player saves in the new game (F5, a camp rest or the
/// pause menu's Save), which replaces it. When a save file exists, New game asks first and says so.</item>
/// <item><b>Continue</b> reads the save file and loads the level with it (<see cref="SaveGame.QueuePending"/>). Disabled when there is no readable save.</item>
/// <item><b>Settings</b> and <b>Credits</b> open the shared <see cref="SettingsScreen"/> and the <see cref="CreditsScreen"/>; Esc goes back.</item>
/// </list>
/// Clears any pause left over from a level (<see cref="GamePause.Reset"/>). The window title is the project's; the "working title" line is not a game name.
/// </summary>
public partial class MainMenu : Control
{
    private readonly MainMenuFlow _flow = new();
    private readonly Dictionary<MainMenuEntry, Button> _buttons = new();
    private Control? _menuBox;
    private Control? _confirmBox;
    private SettingsScreen? _settings;
    private CreditsScreen? _credits;
    private Label? _status;

    public override void _Ready()
    {
        GamePause.Reset(GetTree());
        AudioDirector.Instance?.StopMusic(0.5f);
        InputSetup.EnsureDefaults();
        Build();
        ShowPage();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed("ui_cancel") || @event is InputEventKey { Echo: true }) return;
        if (_settings is { IsCapturing: true }) return;
        if (_flow.Back())
        {
            GetViewport().SetInputAsHandled();
            AudioDirector.Play(Game.Core.Audio.CueIds.UiClick);
            ShowPage();
        }
    }

    private void ShowPage()
    {
        MainPage page = _flow.Page;
        if (_menuBox != null) _menuBox.Visible = page == MainPage.Menu;
        if (_confirmBox != null) _confirmBox.Visible = page == MainPage.ConfirmNewGame;
        if (_settings != null) _settings.Visible = page == MainPage.Settings;
        if (_credits != null) _credits.Visible = page == MainPage.Credits;
        if (page != MainPage.Menu) return;
        bool hasSave = SaveGame.HasValidSave();
        foreach ((MainMenuEntry entry, Button b) in _buttons) b.Disabled = !ShellMenus.Enabled(entry, hasSave);
        if (_status != null)
            _status.Text = SaveGame.FileExists() && !hasSave ? "The save file can't be read (see the Output panel); Continue is off." : "";
        // Continue when there is a save, otherwise New game: the key and gamepad focus starts on the likely choice.
        _buttons[hasSave ? MainMenuEntry.Continue : MainMenuEntry.NewGame].GrabFocus();
    }

    private void Go(MainPage page)
    {
        _flow.Go(page);
        AudioDirector.Play(Game.Core.Audio.CueIds.UiClick);
        ShowPage();
    }

    private void OnEntry(MainMenuEntry entry)
    {
        switch (entry)
        {
            case MainMenuEntry.NewGame:
                if (ShellMenus.NewGameNeedsConfirm(SaveGame.FileExists())) Go(MainPage.ConfirmNewGame);
                else StartNewGame();
                break;
            case MainMenuEntry.Continue:
                Continue();
                break;
            case MainMenuEntry.Settings:
                Go(MainPage.Settings);
                break;
            case MainMenuEntry.Credits:
                Go(MainPage.Credits);
                break;
            default:
                GetTree().Quit();
                break;
        }
    }

    private void StartNewGame()
    {
        SaveGame.ClearPending(); // the save file itself is left alone
        GetTree().ChangeSceneToFile(GameScenes.Level);
    }

    private void Continue()
    {
        if (!SaveGame.TryRead(SaveGame.DefaultPath, out SaveGameData? data, out string error) || data == null)
        {
            GD.PushError($"MainMenu: cannot continue: {error}");
            if (_status != null) _status.Text = "The save file can't be read (see the Output panel).";
            ShowPage();
            return;
        }
        SaveGame.QueuePending(data);
        GetTree().ChangeSceneToFile(GameScenes.Level);
    }

    private void Build()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        var bg = new ColorRect { Color = new Color(0.06f, 0.055f, 0.05f), MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        // Main buttons.
        VBoxContainer menu = MenuUi.MakeColumn(10);
        menu.Alignment = BoxContainer.AlignmentMode.Center;
        _menuBox = menu;
        center.AddChild(menu);
        menu.AddChild(Centered(MenuUi.MakeLabel("Iso ARPG", 40, MenuUi.Gold)));
        menu.AddChild(Centered(MenuUi.MakeLabel("working title", 12, MenuUi.Dim)));
        menu.AddChild(new Control { CustomMinimumSize = new Vector2(0, 16) });
        foreach (MainMenuEntry entry in ShellMenus.MainEntries)
        {
            MainMenuEntry e = entry;
            Button b = MenuUi.MakeButton(ShellMenus.Label(entry), () => OnEntry(e), 260f);
            menu.AddChild(b);
            _buttons[entry] = b;
        }
        _status = MenuUi.MakeLabel("", 12, MenuUi.Warn, wrap: true);
        _status.CustomMinimumSize = new Vector2(260, 0);
        menu.AddChild(_status);

        // New game confirmation (only when a save exists).
        var confirm = new PanelContainer();
        confirm.AddThemeStyleboxOverride("panel", MenuUi.PanelStyle());
        _confirmBox = confirm;
        center.AddChild(confirm);
        VBoxContainer cc = MenuUi.MakeColumn(10);
        confirm.AddChild(cc);
        cc.AddChild(MenuUi.MakeLabel("New game", 22, MenuUi.Gold));
        var text = MenuUi.MakeLabel(ShellMenus.NewGameConfirmText, 14, Colors.White, wrap: true);
        text.CustomMinimumSize = new Vector2(380, 0);
        cc.AddChild(text);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(MenuUi.MakeButton("Start new game", StartNewGame, 180f));
        row.AddChild(MenuUi.MakeButton("Cancel", () => { _flow.Back(); ShowPage(); }, 120f));
        cc.AddChild(row);

        _settings = new SettingsScreen();
        _settings.BackPressed += () => { _flow.Back(); AudioDirector.Play(Game.Core.Audio.CueIds.UiClick); ShowPage(); };
        center.AddChild(_settings);

        _credits = new CreditsScreen();
        _credits.BackPressed += () => { _flow.Back(); AudioDirector.Play(Game.Core.Audio.CueIds.UiClick); ShowPage(); };
        center.AddChild(_credits);
    }

    private static Control Centered(Label l)
    {
        l.HorizontalAlignment = HorizontalAlignment.Center;
        return l;
    }
}
