using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Dialogue;
using Game.Core.Events;
using Game.Core.Npcs;
using Game.Core.Quests;
using Game.Core.Shell;
using Game.Data;
using Game.Nodes.Items;
using Game.Nodes.Npcs;
using Game.Nodes.Quests;
using Game.Nodes.Shell;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes.Dialogues;

/// <summary>
/// Runs conversations with <see cref="Npc"/>s. The <c>InteractDirector</c> finds who E applies to (pickup, then a door or
/// dock, then the nearest NPC or chest) and calls <see cref="Start"/>; this publishes <see cref="TalkedTo"/> on the bus
/// (TalkTo quest objectives count it), walks a Core <see cref="DialogueSession"/> and shows it in the
/// <see cref="DialoguePanel"/>. It is also the <see cref="IDialogueContext"/>: conditions and actions read and change the
/// <see cref="QuestTracker"/>'s log, the player's bag and the <see cref="Flags"/> (saved with save v4).
/// While a conversation is open the player can't move or attack (<see cref="Player.InputLocked"/>) and the world is paused
/// (<see cref="GamePause"/>, reason Conversation): enemies, hunger, camp timers and animations stand still, and only the dialogue
/// box (the "always" process mode) keeps running. The pause ends when the conversation does, also if this node leaves the tree.
/// <see cref="SaveGame"/> refuses to save while <see cref="IsOpen"/>. Lives in the level (group "dialogue").
/// </summary>
public partial class DialogueController : Node, IDialogueContext
{
    public const string Group = "dialogue";

    [Export] public Player? Player { get; set; }
    [Export] public QuestTracker? Quests { get; set; }
    /// <summary>The area loader (door/stop priority, NPC validation). If unset, the scene root when it is a <see cref="LevelBuilder"/>.</summary>
    [Export] public LevelBuilder? Level { get; set; }

    /// <summary>The dialogue flags (reset by a scene reload, restored by a load).</summary>
    public GameFlags Flags { get; } = new();

    public DialogueSession? Session { get; private set; }
    public bool IsOpen => Session?.IsOpen == true;
    public Npc? Speaker { get; private set; }

    /// <summary>The name over the line: the node's speaker, or the NPC's own name.</summary>
    public string SpeakerName => string.IsNullOrWhiteSpace(Session?.Speaker) ? Speaker?.DisplayName ?? "" : Session!.Speaker;

    /// <summary>Raised after the conversation starts, moves on or ends (the panel refreshes).</summary>
    public event Action? Updated;

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        Player ??= GetTree().GetFirstNodeInGroup("player") as Player;
        Quests ??= GetTree().GetFirstNodeInGroup(QuestTracker.Group) as QuestTracker;
        Level ??= GetTree().CurrentScene as LevelBuilder ?? GetParent() as LevelBuilder;
        Callable.From(Validate).CallDeferred(); // after the level has built its first area
    }

    /// <summary>Replaces the flags with a saved list. Called by <see cref="SaveGame"/> on load.</summary>
    public void RestoreFlags(IEnumerable<string>? saved) => Flags.Load(saved);

    // --- the conversation ------------------------------------------------------------------------------------------

    public bool Start(Npc npc)
    {
        if (IsOpen || Player == null || Player.IsDead || npc.Data?.Dialogue == null) return false;
        Speaker = npc;
        // Before the entry node is chosen, so a TalkTo objective this completes is already visible to the greeting.
        GameEvents.Publish(new TalkedTo(npc.Data.Id));
        Session = DialogueSession.Begin(npc.Data.Dialogue.ToCore(), this);
        if (Session == null)
        {
            Hud.Message($"{npc.DisplayName} has nothing to say.");
            Speaker = null;
            return false;
        }
        Player.InputLocked = true;
        Player.StopMoving();
        npc.FaceToward(Player.GlobalPosition);
        GamePause.Set(GetTree(), PauseReason.Conversation, true);
        Updated?.Invoke();
        return true;
    }

    public void Advance()
    {
        if (!IsOpen) return;
        Session!.Advance();
        AfterStep();
    }

    public void Choose(int visibleIndex)
    {
        if (!IsOpen) return;
        Session!.Choose(visibleIndex);
        AfterStep();
    }

    public void Close()
    {
        if (Session == null) return;
        Session.Close();
        AfterStep();
    }

    private void AfterStep()
    {
        if (Session is { IsOpen: false })
        {
            Session = null;
            if (Player != null && IsInstanceValid(Player)) Player.InputLocked = false;
            if (Speaker != null && IsInstanceValid(Speaker)) Speaker.ResetFacing();
            Speaker = null;
            GamePause.Set(GetTree(), PauseReason.Conversation, false);
        }
        Updated?.Invoke();
    }

    public override void _ExitTree()
    {
        if (IsOpen && Player != null && IsInstanceValid(Player)) Player.InputLocked = false;
        GamePause.Set(GetTree(), PauseReason.Conversation, false); // SceneTree.Paused outlives a scene reload
    }

    // --- IDialogueContext ------------------------------------------------------------------------------------------

    public QuestStatus StatusOfQuest(string questId) => Quests?.Log.StatusOf(questId) ?? QuestStatus.NotStarted;

    public int ItemCount(string itemId) => Player?.Inventory?.Items.CountOf(itemId) ?? 0;

    public bool HasFlag(string flag) => Flags.Has(flag);

    public void StartQuest(string questId)
    {
        if (Quests == null) GD.PushWarning($"DialogueController: no QuestTracker; cannot start quest '{questId}'.");
        else Quests.StartQuest(questId);
    }

    public void GiveItem(string itemId, int count)
    {
        PlayerInventory? inv = Player?.Inventory;
        if (inv == null || !inv.Catalog.TryGet(itemId, out _))
        {
            GD.PushWarning($"DialogueController: cannot give item '{itemId}' (not in the item database).");
            return;
        }
        int left = inv.Items.Add(itemId, count);
        // What doesn't fit lands at the player's feet, like quest rewards.
        if (left > 0 && inv.Find(itemId) is { } data && Player!.GetParent() is Node level)
            ItemPickup.Spawn(level, data, left, Player.GlobalPosition);
        Hud.Message(count > 1 ? $"Received {ItemName(itemId)} x{count}" : $"Received {ItemName(itemId)}");
    }

    public void TakeItem(string itemId, int count)
    {
        if (Player?.Inventory is not { } inv) return;
        int removed = inv.Items.Remove(itemId, count);
        if (removed > 0) Hud.Message(removed > 1 ? $"Gave {ItemName(itemId)} x{removed}" : $"Gave {ItemName(itemId)}");
    }

    public void SetFlag(string flag, bool on) => Flags.Set(flag, on);

    private string ItemName(string id) => Player?.Inventory?.Find(id)?.DisplayName ?? id;

    // --- data checks -----------------------------------------------------------------------------------------------

    /// <summary>Logs errors in the NPCs placed in the world and their dialogues (the tests and check_scenes.py check the shipped data).</summary>
    private void Validate()
    {
        if (Level?.World == null) return;
        LevelBuilder level = Level;
        var npcs = new Dictionary<string, NpcData>();
        var dialogues = new Dictionary<string, DialogueData>();
        var placements = new Dictionary<string, IReadOnlyList<NpcPlacement>>();
        foreach (AreaData area in level.World.Areas.Where(a => a != null))
        {
            placements[area.Id] = area.Npcs.Where(p => p != null).Select(p => p.ToCore()).ToList();
            foreach (NpcData? n in area.Npcs.Where(p => p?.Npc != null).Select(p => p.Npc))
            {
                npcs[n!.Id] = n;
                if (n.Dialogue != null) dialogues[n.Dialogue.Id] = n.Dialogue;
            }
        }
        PlayerInventory? inv = Player?.Inventory;
        inv?.EnsureInitialized();
        Func<string, bool>? items = inv != null ? id => inv.Catalog.TryGet(id, out _) : null;
        Func<string, bool>? quests = Quests != null ? id => Quests.Log.Find(id) != null : null;
        MapData? MapOf(string id) => level.Layout is { } l && l.Contains(id) ? l.MapOf(id) : null;
        var errors = NpcValidation.Validate(npcs.Values.Select(n => n.ToCore()).ToList(), placements, dialogues.ContainsKey, MapOf);
        errors.AddRange(DialogueValidation.Validate(dialogues.Values.Select(d => d.ToCore()).ToList(), quests, items));
        foreach (string e in errors) GD.PushError($"DialogueController: {e}");
    }
}
