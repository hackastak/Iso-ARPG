using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Audio;
using Game.Core.Events;
using Game.Core.Quests;
using Game.Core.Save;
using Game.Data;
using Game.Nodes;
using Game.Nodes.Audio;
using Game.Nodes.Items;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes.Quests;

/// <summary>
/// Runs the player's quests: holds the Core <see cref="QuestLog"/> built from <see cref="Book"/>, feeds it every
/// <see cref="GameEvent"/> from <see cref="GameEvents.Bus"/>, grants item rewards (into the bag; what doesn't fit is
/// dropped at the player's feet), and shows HUD toasts. <see cref="SaveGame"/> saves and restores the log. Starts the
/// new-game quests in _Ready; a loaded save replaces that state. Also holds which quest is tracked (<see cref="Tracking"/>:
/// the newest started quest unless the player picks one in the journal or cycles with T) for the objective marker.
/// Lives in the level (group "quest_tracker").
/// </summary>
public partial class QuestTracker : Node
{
    public const string Group = "quest_tracker";

    /// <summary>All quests and chapters (resources/quests/quest_book.tres).</summary>
    [Export] public QuestBookData? Book { get; set; }
    [Export] public Player? Player { get; set; }

    public QuestLog Log { get; private set; } = new(Array.Empty<QuestDef>());
    public IReadOnlyList<ChapterDef> Chapters { get; private set; } = Array.Empty<ChapterDef>();

    /// <summary>Which active quest the marker, compass and HUD line follow.</summary>
    public QuestTracking Tracking { get; } = new();

    /// <summary>The tracked quest, or null.</summary>
    public QuestDef? TrackedQuest => Tracking.TrackedId is { } id ? Log.Find(id) : null;

    /// <summary>Raised after any change (start, progress, completion, load): the journal refreshes.</summary>
    public event Action? Changed;

    private IDisposable? _subscription;

    public override void _EnterTree()
    {
        AddToGroup(Group);
        (List<QuestDef> quests, List<ChapterDef> chapters) = Book?.ToCore() ?? (new List<QuestDef>(), new List<ChapterDef>());
        Log = new QuestLog(quests);
        Chapters = chapters;
        _subscription = GameEvents.Bus.Subscribe<GameEvent>(OnEvent);
    }

    public override void _ExitTree()
    {
        _subscription?.Dispose();
        _subscription = null;
    }

    public override void _Ready()
    {
        InputSetup.EnsureDefaults();
        Player ??= GetTree().GetFirstNodeInGroup("player") as Player;
        if (Book == null) GD.PushWarning("QuestTracker: no quest book set; there are no quests.");
        Validate();
        Apply(Log.StartNewGame());
    }

    /// <summary>The display name of an item id (for reward lines), or the id.</summary>
    public string ItemName(string id) => Player?.Inventory?.Find(id)?.DisplayName ?? id;

    /// <summary>Replaces the log with a saved one (no toasts, no rewards). Called by <see cref="SaveGame"/> before the area is rebuilt.</summary>
    public void Restore(List<QuestSaveData>? saved, string? trackedQuest = null)
    {
        foreach (string w in Log.Load(saved)) GD.PushWarning($"QuestTracker: {w}");
        Tracking.Restore(Log, trackedQuest);
        Changed?.Invoke();
    }

    /// <summary>Tracks an active quest (the journal's Track button). False if it isn't active.</summary>
    public bool Track(string id, bool announce = true)
    {
        if (!Tracking.Track(Log, id)) return false;
        if (announce) Announce();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Cycles the tracked quest (T). False if no quest is active.</summary>
    public bool TrackNext()
    {
        if (Tracking.Next(Log) == null) return false;
        Announce();
        Changed?.Invoke();
        return true;
    }

    private void Announce()
    {
        if (TrackedQuest is { } q) Hud.Toast($"Tracking: {q.Title}");
        AudioDirector.Play(CueIds.UiClick);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputSetup.TrackQuest)) return;
        if (GetTree().GetFirstNodeInGroup(Dialogues.DialogueController.Group) is Dialogues.DialogueController { IsOpen: true }) return;
        if (Log.Active.Count() < 2) { Hud.Message(Log.Active.Any() ? "Only one quest is active" : "No active quests"); return; }
        GetViewport().SetInputAsHandled();
        TrackNext();
    }

    /// <summary>Starts a quest by id (for scripts and later NPCs). False if it is unknown or already started.</summary>
    public bool StartQuest(string id)
    {
        List<QuestUpdate> u = Log.Start(id);
        Apply(u);
        return u.Count > 0;
    }

    private void OnEvent(GameEvent e)
    {
        if (!IsInsideTree()) return;
        Apply(Log.Handle(e));
    }

    private void Apply(List<QuestUpdate> updates)
    {
        if (updates.Count == 0) return;
        Tracking.Apply(updates);
        foreach (QuestUpdate u in updates)
        {
            GD.Print($"QuestTracker: {u.Kind} '{u.Quest.Id}'" + (u.Kind == QuestUpdateKind.Progressed ? $" objective {u.Objective + 1}: {u.Progress}/{u.Required}" : ""));
            Hud.Toast(QuestText.Toast(u));
            AudioDirector.Play(u.Kind switch
            {
                QuestUpdateKind.Started => CueIds.QuestStart,
                QuestUpdateKind.Completed => CueIds.QuestComplete,
                _ => CueIds.QuestProgress,
            });
            if (u.Kind == QuestUpdateKind.Completed) GrantRewards(u.Quest);
        }
        Changed?.Invoke();
    }

    private void GrantRewards(QuestDef quest)
    {
        if (quest.Rewards.Count == 0) return;
        PlayerInventory? inv = Player?.Inventory;
        if (inv == null)
        {
            GD.PushWarning($"QuestTracker: no player inventory; rewards of '{quest.Id}' are lost.");
            return;
        }
        inv.EnsureInitialized();
        var got = new List<string>();
        foreach (RewardDef r in quest.Rewards)
        {
            if (!inv.Catalog.TryGet(r.ItemId, out _))
            {
                GD.PushWarning($"QuestTracker: reward item '{r.ItemId}' of '{quest.Id}' is not in the item database.");
                continue;
            }
            int left = inv.Items.Add(r.ItemId, r.Count);
            if (left > 0 && inv.Find(r.ItemId) is { } data && Player != null && Player.GetParent() is Node level)
                ItemPickup.Spawn(level, data, left, Player.GlobalPosition);
            got.Add(r.Count > 1 ? $"{ItemName(r.ItemId)} x{r.Count}" : ItemName(r.ItemId));
        }
        if (got.Count > 0) Hud.Toast("Reward: " + string.Join(", ", got));
    }

    private void Validate()
    {
        PlayerInventory? inv = Player?.Inventory;
        inv?.EnsureInitialized();
        LevelBuilder? level = GetParent() as LevelBuilder ?? GetTree().CurrentScene as LevelBuilder;
        Func<string, bool>? items = inv != null ? id => inv.Catalog.TryGet(id, out _) : null;
        Func<string, bool>? areas = level?.World != null ? id => level.World.Find(id) != null : null;
        Func<string, bool>? npcs = level?.World != null
            ? id => level.World.Areas.Any(a => a != null && a.Npcs.Any(p => p?.Npc != null && p.Npc.Id == id))
            : null;
        foreach (string e in QuestValidation.Validate(Log.Quests, Chapters, items, areas, npcExists: npcs))
            GD.PushError($"QuestTracker: {e}");
    }
}
