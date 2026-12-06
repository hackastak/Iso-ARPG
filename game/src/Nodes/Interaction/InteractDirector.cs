using System.Collections.Generic;
using Game.Core.Interaction;
using Game.Nodes.Chests;
using Game.Nodes.Dialogues;
using Game.Nodes.Npcs;
using Godot;

namespace Game.Nodes.Interaction;

/// <summary>
/// Decides who gets E when several things are in reach, and highlights the winner. Priority (see
/// <see cref="InteractPriority"/>): a pickup in reach, then the door or travel stop the player is standing on, then the
/// nearest talkable NPC or closed chest. Lives in the level (group "interact_director"); the inventory still handles
/// pickups, the <see cref="LevelBuilder"/> still handles doors and docks.
/// </summary>
public partial class InteractDirector : Node
{
    public const string Group = "interact_director";

    [Export] public Player? Player { get; set; }
    [Export] public LevelBuilder? Level { get; set; }
    [Export] public DialogueController? Dialogue { get; set; }

    private Npc? _npc;
    private Chest? _chest;

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        Player ??= GetTree().GetFirstNodeInGroup("player") as Player;
        Level ??= GetTree().CurrentScene as LevelBuilder ?? GetParent() as LevelBuilder;
        Dialogue ??= GetTree().GetFirstNodeInGroup(DialogueController.Group) as DialogueController;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Dialogue?.IsOpen == true)
        {
            SetWinner(null, null);
            return;
        }
        (Npc? npc, Chest? chest) = FindWinner();
        SetWinner(npc, chest);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputSetup.Interact)) return;
        if (Dialogue?.IsOpen == true) return;
        (Npc? npc, Chest? chest) = FindWinner();
        if (npc == null && chest == null) return;
        GetViewport().SetInputAsHandled();
        if (npc != null) Dialogue?.Start(npc);
        else chest?.TryOpen();
    }

    /// <summary>The NPC or closed chest E would use right now (after pickups and doors/docks have been yielded to).</summary>
    private (Npc? Npc, Chest? Chest) FindWinner()
    {
        if (Player == null || Player.IsDead || Player.InputLocked || Level?.IsTravelling == true) return (null, null);
        if (Player.Inventory?.HasPickupInReach == true || Level?.HasInteractTarget == true) return (null, null);

        var options = new List<NearbyOption>();
        var npcs = new List<Npc>();
        var chests = new List<Chest>();
        foreach (Node n in GetTree().GetNodesInGroup(Npc.Group))
        {
            if (n is not Npc { Data.Dialogue: not null } npc || npc.IsQueuedForDeletion()) continue;
            npcs.Add(npc);
            options.Add(new NearbyOption(InteractTarget.Npc, npcs.Count - 1,
                new System.Numerics.Vector2(npc.GlobalPosition.X, npc.GlobalPosition.Y), npc.Data!.TalkRange));
        }
        foreach (Node n in GetTree().GetNodesInGroup(Chest.Group))
        {
            if (n is not Chest { Data: not null, IsOpen: false } chest || chest.IsQueuedForDeletion()) continue;
            chests.Add(chest);
            options.Add(new NearbyOption(InteractTarget.Chest, chests.Count - 1,
                new System.Numerics.Vector2(chest.GlobalPosition.X, chest.GlobalPosition.Y), chest.OpenRange));
        }
        if (InteractPriority.PickNearby(new System.Numerics.Vector2(Player.GlobalPosition.X, Player.GlobalPosition.Y), options)
            is not { } pick) return (null, null);
        return pick.Kind == InteractTarget.Npc ? (npcs[pick.Index], null) : (null, chests[pick.Index]);
    }

    private void SetWinner(Npc? npc, Chest? chest)
    {
        if (npc == _npc && chest == _chest) return;
        if (_npc != null && IsInstanceValid(_npc)) _npc.SetHighlighted(false);
        if (_chest != null && IsInstanceValid(_chest)) _chest.SetHighlighted(false);
        _npc = npc;
        _chest = chest;
        _npc?.SetHighlighted(true);
        _chest?.SetHighlighted(true);
    }
}
