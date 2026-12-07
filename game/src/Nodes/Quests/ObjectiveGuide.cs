using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Quests;
using Game.Core.World;
using Game.Data;
using Game.Nodes.Dialogues;
using Game.Nodes.Enemies;
using Godot;

namespace Game.Nodes.Quests;

/// <summary>
/// Works out, every frame, what the tracked quest points at: the objective to show (<see cref="Focus"/>, its HUD
/// <see cref="Line"/>) and where the marker goes (<see cref="Current"/>: the target itself if it is in a loaded area,
/// else the next exit towards it). Draws the bobbing world marker (<see cref="ObjectiveMarker"/>, a child of the level
/// on a top layer); the HUD's <see cref="UI.ObjectiveHud"/> reads this node for the compass arrow and the line. Everything is
/// hidden (<see cref="Active"/> false) during a conversation, a door/boat fade and when dead. The decisions are in Core
/// (<see cref="ObjectiveFocus"/>, <see cref="ObjectiveTargets"/>, <see cref="AreaGraph"/>, <see cref="ObjectiveGuidance"/>).
/// Lives in the level (group "objective_guide").
/// </summary>
public partial class ObjectiveGuide : Node
{
    public const string Group = "objective_guide";

    /// <summary>How far above the target's feet the marker floats (pixels).</summary>
    [Export(PropertyHint.Range, "0,160,1")] public float MarkerHeight { get; set; } = 52f;

    /// <summary>False while hidden (dialogue, travel, dead) or with nothing tracked.</summary>
    public bool Active { get; private set; }
    public FocusedObjective? Focus { get; private set; }
    /// <summary>"Quest title: Defeat the bandits 1/3"; empty with nothing tracked.</summary>
    public string Line { get; private set; } = "";
    /// <summary>Where the marker is; null = nothing to point at (no target, unreachable, or already here).</summary>
    public Guide? Current { get; private set; }
    /// <summary>Distance to <see cref="Current"/> in map tiles.</summary>
    public float Tiles { get; private set; }
    /// <summary>"Dock to Harbor" for an exit marker; empty for a target in the loaded areas.</summary>
    public string Hint { get; private set; } = "";
    /// <summary>The marker's global position (above the target), for the compass.</summary>
    public Vector2 MarkerGlobal { get; private set; }

    private LevelBuilder? _level;
    private QuestTracker? _tracker;
    private DialogueController? _dialogue;
    private Player? _player;
    private TargetIndex? _index;
    private AreaGraph? _graph;
    private ObjectiveMarker? _marker;

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        _level = GetParent() as LevelBuilder ?? GetTree().CurrentScene as LevelBuilder;
        _tracker = GetTree().GetFirstNodeInGroup(QuestTracker.Group) as QuestTracker;
        _dialogue = GetTree().GetFirstNodeInGroup(DialogueController.Group) as DialogueController;
        _player = GetTree().GetFirstNodeInGroup("player") as Player;
        _marker = new ObjectiveMarker { Name = "ObjectiveMarker", Visible = false };
        if (_level != null) _level.CallDeferred(Node.MethodName.AddChild, _marker);
        else AddChild(_marker);
    }

    public override void _Process(double delta)
    {
        Refresh();
        if (_marker == null) return;
        bool show = Active && Current != null;
        _marker.Visible = show;
        if (!show) return;
        _marker.GlobalPosition = MarkerGlobal;
        _marker.Exit = Current!.Kind == GuideKind.Exit;
    }

    private void Refresh()
    {
        Active = false;
        Focus = null;
        Current = null;
        Line = "";
        Hint = "";
        _tracker ??= GetTree().GetFirstNodeInGroup(QuestTracker.Group) as QuestTracker;
        _dialogue ??= GetTree().GetFirstNodeInGroup(DialogueController.Group) as DialogueController;
        _player ??= GetTree().GetFirstNodeInGroup("player") as Player;
        if (_tracker?.TrackedQuest is not { } quest || _level == null) return;
        if (_index == null && !BuildIndex()) return;
        Focus = ObjectiveFocus.Pick(quest, _tracker.Log, _index);
        if (Focus == null) return;
        Line = ObjectiveFocus.Line(Focus);

        bool hidden = _level.IsTravelling || _dialogue?.IsOpen == true || _player is not { IsDead: false } || _level.CurrentArea == null;
        if (hidden) return;
        Active = true;

        var at = new System.Numerics.Vector2(_player!.Position.X, _player.Position.Y);
        Guide? g = null;
        // Kills with no explicit spot: the nearest living enemy of that kind among the loaded areas.
        if (Focus.Objective is { Kind: Core.Quests.ObjectiveKind.KillCount } o && o.Aim is not { IsPositional: true })
            g = NearestEnemy(o, at);
        if (g == null && Focus.Target is { } target && _index != null && _graph != null)
            g = ObjectiveGuidance.Locate(target, _index.Layout, _graph, _level.CurrentArea!.Id, _level.LoadedAreas, at);
        Current = g;
        if (g == null) return;
        Tiles = ObjectiveGuidance.TileDistance(at, g.World);
        if (g.Hop != null)
        {
            string name = _level.World?.Find(g.TargetArea) is { } a && !string.IsNullOrWhiteSpace(a.DisplayName) ? a.DisplayName : g.TargetArea;
            Hint = $"{ObjectiveGuidance.ExitWord(g.Hop)} to {name}";
        }
        MarkerGlobal = _level.ToGlobal(new Vector2(g.World.X, g.World.Y)) + new Vector2(0, -MarkerHeight);
    }

    private Guide? NearestEnemy(ObjectiveDef o, System.Numerics.Vector2 at)
    {
        Enemy? best = null;
        float bestDist = float.MaxValue;
        foreach (Node n in GetTree().GetNodesInGroup(Enemy.Group))
        {
            if (n is not Enemy e || !IsInstanceValid(e) || e.Data?.ResolvedId != o.Target) continue;
            if (!string.IsNullOrEmpty(o.Area) && e.AreaId != o.Area) continue;
            float d = new Vector2(e.Position.X - at.X, e.Position.Y - at.Y).LengthSquared();
            if (d < bestDist) { bestDist = d; best = e; }
        }
        return best == null ? null : new Guide(GuideKind.Target, new System.Numerics.Vector2(best.Position.X, best.Position.Y), best.AreaId);
    }

    /// <summary>Builds the lookup from the world data (areas, NPC and chest placements). Needs the level's layout, so it waits for it.</summary>
    private bool BuildIndex()
    {
        if (_level?.Layout == null || _level.World == null) return false;
        var npcs = new List<PlacedObject>();
        var chests = new List<PlacedObject>();
        foreach (AreaData? a in _level.World.Areas)
        {
            if (a == null) continue;
            foreach (NpcPlacementData? p in a.Npcs)
                if (p?.Npc != null) npcs.Add(new PlacedObject(a.Id, p.Npc.Id.Trim(), p.CellX, p.CellY));
            foreach (ChestPlacementData? p in a.Chests)
                if (p?.Chest != null) chests.Add(new PlacedObject(a.Id, p.Chest.Id.Trim(), p.CellX, p.CellY));
        }
        _index = new TargetIndex(_level.Layout, npcs, chests);
        _graph = new AreaGraph(_level.World.ToCore());
        foreach (string e in ObjectiveTargets.Validate(_tracker!.Log.Quests, _index)) GD.PushError($"ObjectiveGuide: {e}");
        return true;
    }
}
