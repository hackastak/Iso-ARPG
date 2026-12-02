using System;
using System.Collections.Generic;
using Game.Core.Save;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes;

/// <summary>
/// Quick save (F5) and quick load (F9). Writes <see cref="SaveGameData"/> as JSON to <see cref="SavePath"/>
/// (user:// = the per-user Godot data folder). Loading reloads the current scene (fresh enemies, no ground items) and
/// then restores the player's position, health, inventory and equipment once the level has been built.
/// The format and the restore rules live in Core (<see cref="SaveSerializer"/>); this node only does file I/O.
/// </summary>
public partial class SaveGame : Node
{
    [Export] public Player? Player { get; set; }
    [Export] public string SavePath { get; set; } = "user://savegame.json";

    /// <summary>Survives the scene reload between "load pressed" and "level ready".</summary>
    private static SaveGameData? _pending;

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        Player ??= GetTree().GetFirstNodeInGroup("player") as Player;
        if (_pending != null)
        {
            SaveGameData data = _pending;
            _pending = null;
            // Deferred: LevelBuilder (the scene root) places the player at the map start in its own _Ready, after ours.
            Callable.From(() => Apply(data)).CallDeferred();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputSetup.QuickSave))
        {
            GetViewport().SetInputAsHandled();
            Save();
        }
        else if (@event.IsActionPressed(InputSetup.QuickLoad))
        {
            GetViewport().SetInputAsHandled();
            Load();
        }
    }

    public bool Save()
    {
        if (Player?.Inventory == null || Player.Health == null) return false;
        if (Player.IsDead)
        {
            Hud.Message("Can't save while dead");
            return false;
        }
        var data = new SaveGameData
        {
            SavedAtUtc = DateTime.UtcNow.ToString("o"),
            Level = GetTree().CurrentScene?.SceneFilePath ?? "",
        };
        SaveSerializer.CaptureLoadout(Player.Inventory.Items, Player.Inventory.Equipment, data.Player);
        data.Player.X = Player.GlobalPosition.X;
        data.Player.Y = Player.GlobalPosition.Y;
        data.Player.Health = Player.Health.Current;

        using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushError($"SaveGame: cannot write {SavePath} ({FileAccess.GetOpenError()}).");
            Hud.Message("Save failed");
            return false;
        }
        file.StoreString(SaveSerializer.ToJson(data));
        GD.Print($"SaveGame: saved to {ProjectSettings.GlobalizePath(SavePath)}");
        Hud.Message("Game saved (F9 to load)");
        return true;
    }

    public bool Load()
    {
        if (!FileAccess.FileExists(SavePath))
        {
            Hud.Message("No save yet (F5 to save)");
            return false;
        }
        using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushError($"SaveGame: cannot open {SavePath} ({FileAccess.GetOpenError()}).");
            Hud.Message("Load failed (see the Output panel)");
            return false;
        }
        if (!SaveSerializer.TryFromJson(file.GetAsText(), out SaveGameData? data, out string error) || data == null)
        {
            GD.PushError($"SaveGame: cannot load {SavePath}: {error}");
            Hud.Message("Load failed (see the Output panel)");
            return false;
        }
        _pending = data;
        Engine.TimeScale = 1.0; // in case a hit-stop was running
        GetTree().ReloadCurrentScene();
        return true;
    }

    private void Apply(SaveGameData data)
    {
        if (Player?.Inventory == null || !IsInstanceValid(Player)) return;
        Player.GlobalPosition = new Vector2(data.Player.X, data.Player.Y);
        List<string> warnings = SaveSerializer.RestoreLoadout(data.Player, Player.Inventory.Items, Player.Inventory.Equipment);
        foreach (string w in warnings) GD.PushWarning($"SaveGame: {w}");
        Player.Health?.SetCurrent(data.Player.Health);
        GetViewport().GetCamera2D()?.ResetSmoothing();
        Hud.Message(warnings.Count == 0 ? "Game loaded" : $"Game loaded ({warnings.Count} warning(s), see Output)");
    }
}
