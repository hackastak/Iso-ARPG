using System;
using System.Collections.Generic;
using Game.Core.Save;
using Game.Core.Shell;
using Game.Core.World;
using Game.Nodes.Dialogues;
using Game.Nodes.Quests;
using Game.Nodes.Shell;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes;

/// <summary>
/// Quick save (F5) and quick load (F9). Writes <see cref="SaveGameData"/> as JSON to <see cref="SavePath"/>
/// (user:// = the per-user Godot data folder). Saves the current area, the player (position in that area, health,
/// inventory, equipment), every area's state (defeated enemies, ground items), the quest log (v3), the dialogue flags (v4), opened world objects such as chests (v5) and the tracked quest (v6), item rarity and rolled affixes (v7), the hunger meter (v8) and the camps the player set up (v9). Saving is refused during a conversation. Loading reloads the scene (a clean
/// slate, like R) and then rebuilds the saved area (and its seamless neighbours) from that state and restores the
/// player. Positions are stored in the current area's own pixel coordinates, so they don't depend on where the area
/// sits in the world layout. Version 1 saves (before areas) are migrated: they load in the world's start area with
/// no world state, as they always did; version 2 saves load with no quests started, versions before 4 with no flags set, versions before 5 with no objects opened, and versions before 6 with the first active quest tracked, versions before 7 with every item plain (Common), versions before 8 with the hunger meter full and versions before 9 with no camps.
/// The format and the restore rules live in Core (<see cref="SaveSerializer"/>); this node only does file I/O. When a save may be written
/// is Core too (<see cref="SaveRules"/>). The main menu's Continue reads the file with <see cref="TryRead"/> and hands the result to the
/// level with <see cref="QueuePending"/>. Runs while the game is paused so F9 still works behind a conversation (F5 and F9 are ignored
/// while the pause menu is up; it has its own Save and Load buttons).
/// </summary>
public partial class SaveGame : Node
{
    /// <summary>Group of the save node, so the camp can save when you rest.</summary>
    public const string Group = "save_game";

    public override void _EnterTree() => AddToGroup(Group);

    [Export] public Player? Player { get; set; }
    /// <summary>The save file (user:// = the per-user Godot data folder).</summary>
    public const string DefaultPath = "user://savegame.json";

    [Export] public string SavePath { get; set; } = DefaultPath;
    /// <summary>The area loader. If unset, the scene root when it is a <see cref="LevelBuilder"/>.</summary>
    [Export] public LevelBuilder? Level { get; set; }
    /// <summary>Quest state to save. If unset, the node in group "quest_tracker" (none = quests aren't saved).</summary>
    [Export] public QuestTracker? Quests { get; set; }
    /// <summary>The conversation runner: its flags are saved, and saving waits while a conversation is open. If unset, the node in group "dialogue".</summary>
    [Export] public DialogueController? Dialogue { get; set; }

    /// <summary>Survives the scene reload between "load pressed" and "level ready".</summary>
    private static SaveGameData? _pending;

    /// <summary>Makes the next level that is built load this save (the main menu's Continue; the level calls this node's _Ready, which applies it).</summary>
    public static void QueuePending(SaveGameData data) => _pending = data;

    /// <summary>Forgets a queued save (New game).</summary>
    public static void ClearPending() => _pending = null;

    /// <summary>True if the save file exists (it may still be unreadable, see <see cref="TryRead"/>).</summary>
    public static bool FileExists(string path = DefaultPath) => Godot.FileAccess.FileExists(path);

    /// <summary>Reads and parses a save file. False (with the reason) if it is missing, can't be opened or isn't a valid save.</summary>
    public static bool TryRead(string path, out SaveGameData? data, out string error)
    {
        data = null;
        if (!Godot.FileAccess.FileExists(path))
        {
            error = "no save file";
            return false;
        }
        using Godot.FileAccess? file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (file == null)
        {
            error = $"cannot open {path} ({Godot.FileAccess.GetOpenError()})";
            return false;
        }
        return SaveSerializer.TryFromJson(file.GetAsText(), out data, out error) && data != null;
    }

    /// <summary>True if there is a save file that reads (the menus enable Continue and Load on this).</summary>
    public static bool HasValidSave(string path = DefaultPath) => TryRead(path, out _, out _);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always; // F9 works behind a conversation, as before the world paused for them
        InputSetup.EnsureDefaults();
        Player ??= GetTree().GetFirstNodeInGroup("player") as Player;
        Level ??= GetTree().CurrentScene as LevelBuilder ?? GetParent() as LevelBuilder;
        Quests ??= GetTree().GetFirstNodeInGroup(QuestTracker.Group) as QuestTracker;
        Dialogue ??= GetTree().GetFirstNodeInGroup(DialogueController.Group) as DialogueController;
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
        if (GamePause.Has(PauseReason.Menu)) return; // the pause menu has its own Save and Load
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

    /// <summary>Writes the save. <paramref name="successMessage"/> replaces the usual "Game saved" line (resting at a camp says what it did).</summary>
    public bool Save(string? successMessage = null)
    {
        if (Player?.Inventory == null || Player.Health == null) return false;
        SaveBlock block = SaveRules.Check(Player.IsDead, Level?.IsTravelling == true, Dialogue?.IsOpen == true); // a door, a swap or a trip is mid-fade
        if (block != SaveBlock.None)
        {
            Hud.Message(SaveRules.Message(block));
            return false;
        }
        var data = new SaveGameData
        {
            SavedAtUtc = DateTime.UtcNow.ToString("o"),
            Level = GetTree().CurrentScene?.SceneFilePath ?? "",
        };
        if (Level?.CurrentArea != null)
        {
            Level.RememberGroundItems();
            data.Area = Level.CurrentArea.Id;
            data.World = Level.State.ToSave();
        }
        if (Quests != null)
        {
            data.Quests = Quests.Log.ToSave();
            data.TrackedQuest = Quests.Tracking.TrackedId ?? "";
        }
        if (Dialogue != null) data.Flags = Dialogue.Flags.ToSave();
        if (Level != null)
        {
            data.Objects = Level.State.ObjectsToSave();
            data.Camps = Level.State.CampsToSave();
        }
        SaveSerializer.CaptureLoadout(Player.Inventory.Items, Player.Inventory.Equipment, data.Player);
        // Area-local pixels: the current area is the one under the feet (on a join cell, the one walked in from).
        Vector2 at = Level?.CurrentArea != null ? Level.ToAreaLocal(Level.CurrentArea.Id, Player.GlobalPosition) : Player.GlobalPosition;
        data.Player.X = at.X;
        data.Player.Y = at.Y;
        data.Player.Health = Player.Health.Current;
        data.Player.HungerFraction = Player.Hunger is { } hunger ? hunger.State.Fraction : 1f;

        using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushError($"SaveGame: cannot write {SavePath} ({FileAccess.GetOpenError()}).");
            Hud.Message("Save failed");
            return false;
        }
        file.StoreString(SaveSerializer.ToJson(data));
        GD.Print($"SaveGame: saved to {ProjectSettings.GlobalizePath(SavePath)}");
        Hud.Message(successMessage ?? $"Game saved ({KeyLabels.OfAction(InputSetup.QuickLoad)} to load)");
        return true;
    }

    public bool Load()
    {
        if (!FileExists(SavePath))
        {
            Hud.Message($"No save yet ({KeyLabels.OfAction(InputSetup.QuickSave)} to save)");
            return false;
        }
        if (!TryRead(SavePath, out SaveGameData? data, out string error) || data == null)
        {
            GD.PushError($"SaveGame: cannot load {SavePath}: {error}");
            Hud.Message("Load failed (see the Output panel)");
            return false;
        }
        _pending = data;
        Engine.TimeScale = 1.0; // in case a hit-stop was running
        GetTree().ReloadCurrentScene(); // the pause menu and the conversation unpause in their _ExitTree
        return true;
    }

    private void Apply(SaveGameData data)
    {
        if (Player?.Inventory == null || !IsInstanceValid(Player)) return;
        var position = new Vector2(data.Player.X, data.Player.Y);
        if (Level?.World is { } world)
        {
            foreach (string note in SaveSerializer.Migrate(data, world.StartArea, id => world.Find(id) != null))
                GD.Print($"SaveGame: {note}");
            // Quests first: rebuilding the area publishes EnteredArea, which must see the saved quest state.
            Quests?.Restore(data.Quests, data.TrackedQuest);
            Dialogue?.RestoreFlags(data.Flags);
            Vector2? at = float.IsFinite(data.Player.X) && float.IsFinite(data.Player.Y) ? position : null;
            // Rebuilds the saved area from the saved state; puts the player at the map start if the position is bad.
            if (!Level.LoadWorld(WorldState.FromSave(data.Area, data.World, data.Objects, data.Camps), data.Area, at))
                GD.PushError($"SaveGame: cannot build area '{data.Area}'; staying in the start area.");
        }
        else
        {
            Quests?.Restore(data.Quests, data.TrackedQuest);
            Dialogue?.RestoreFlags(data.Flags);
            Player.GlobalPosition = position;
        }
        List<string> warnings = SaveSerializer.RestoreLoadout(data.Player, Player.Inventory.Items, Player.Inventory.Equipment);
        foreach (string w in warnings) GD.PushWarning($"SaveGame: {w}");
        Player.Health?.SetCurrent(data.Player.Health);
        Player.Hunger?.RestoreFraction(data.Player.HungerFraction);
        GetViewport().GetCamera2D()?.ResetSmoothing();
        Hud.Message(warnings.Count == 0 ? "Game loaded" : $"Game loaded ({warnings.Count} warning(s), see Output)");
    }
}
