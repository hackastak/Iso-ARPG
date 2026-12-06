using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Dialogue;
using Game.Core.Events;
using Game.Core.Interaction;
using Game.Core.Npcs;
using Game.Core.Quests;
using Game.Data;
using Game.Nodes.Items;
using Game.Nodes.Npcs;
using Game.Nodes.Quests;
using Game.Nodes.UI;
using Godot;

namespace Game.Nodes.Dialogues;

/// <summary>
/// Runs conversations with <see cref="Npc"/>s. Each physics frame it finds the NPC E would talk to (nearest in its talk
/// range, but only when no pickup is in reach and the player isn't standing on a door or travel stop; see
/// <see cref="InteractPriority"/>), highlights it ("[E] Talk to ..."), and on E starts its dialogue: publishes
/// <see cref="TalkedTo"/> on the bus (TalkTo quest objectives count it), walks a Core <see cref="DialogueSession"/> and shows
/// it in the <see cref="DialoguePanel"/>. It is also the <see cref="IDialogueContext"/>: conditions and actions read and
/// change the <see cref="QuestTracker"/>'s log, the player's bag and the <see cref="Flags"/> (saved with save v4).
/// While a conversation is open the player can't move or attack (<see cref="Player.InputLocked"/>); the world keeps
/// running (enemies can still attack), and the conversation closes if the player dies. <see cref="SaveGame"/> refuses to
/// save while <see cref="IsOpen"/>. Lives in the level (group "dialogue").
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

    private Npc? _candidate;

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

    // --- finding who to talk to ------------------------------------------------------------------------------------

    public override void _PhysicsProcess(double delta)
    {
        if (IsOpen)
        {
            if (Player == null || !IsInstanceValid(Player) || Player.IsDead) Close();
            SetCandidate(null);
            return;
        }
        SetCandidate(FindCandidate());
    }

    /// <summary>The NPC E would talk to right now, or null (nobody in range, or a pickup / door / stop takes E).</summary>
    private Npc? FindCandidate()
    {
        if (Player == null || Player.IsDead || Player.InputLocked || Level?.IsTravelling == true) return null;
        var npcs = new List<Npc>();
        var spots = new List<(System.Numerics.Vector2, float)>();
        foreach (Node n in GetTree().GetNodesInGroup(Npc.Group))
        {
            if (n is not Npc { Data.Dialogue: not null } npc || npc.IsQueuedForDeletion()) continue;
            npcs.Add(npc);
            spots.Add((new System.Numerics.Vector2(npc.GlobalPosition.X, npc.GlobalPosition.Y), npc.Data!.TalkRange));
        }
        int i = InteractPriority.Nearest(new System.Numerics.Vector2(Player.GlobalPosition.X, Player.GlobalPosition.Y), spots);
        if (i < 0) return null;
        InteractTarget who = InteractPriority.Choose(Player.Inventory?.HasPickupInReach == true,
            Level?.HasInteractTarget == true, npcInRange: true);
        return who == InteractTarget.Npc ? npcs[i] : null;
    }

    private void SetCandidate(Npc? npc)
    {
        if (npc == _candidate) return;
        if (_candidate != null && IsInstanceValid(_candidate)) _candidate.SetHighlighted(false);
        _candidate = npc;
        _candidate?.SetHighlighted(true);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (IsOpen || !@event.IsActionPressed(InputSetup.Interact)) return;
        if (FindCandidate() is not { } npc) return;
        GetViewport().SetInputAsHandled();
        Start(npc);
    }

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
        }
        Updated?.Invoke();
    }

    public override void _ExitTree()
    {
        if (IsOpen && Player != null && IsInstanceValid(Player)) Player.InputLocked = false;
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
