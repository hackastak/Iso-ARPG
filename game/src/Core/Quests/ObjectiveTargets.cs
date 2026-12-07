using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.World;

namespace Game.Core.Quests;

/// <summary>Where an objective wants the player to go: an area and, optionally, an area-local map cell in it.</summary>
public sealed record ObjectiveTarget(string Area, (int X, int Y)? Cell = null);

/// <summary>An NPC or chest standing on a floor cell of an area (area-local).</summary>
public sealed record PlacedObject(string Area, string Id, int X, int Y);

/// <summary>
/// What target resolution can look up: the world layout (areas, maps, markers) and where NPCs and chests stand.
/// Built by the level from the area data; tests build one from the shipped resources.
/// </summary>
public sealed class TargetIndex
{
    private readonly List<PlacedObject> _npcs;
    private readonly List<PlacedObject> _chests;

    public TargetIndex(WorldLayout layout, IEnumerable<PlacedObject> npcs, IEnumerable<PlacedObject> chests)
    {
        Layout = layout;
        _npcs = npcs.ToList();
        _chests = chests.ToList();
    }

    public WorldLayout Layout { get; }

    public bool HasArea(string id) => !string.IsNullOrEmpty(id) && Layout.Contains(id);

    public PlacedObject? FindNpc(string id, string areaHint = "") => Find(_npcs, id, areaHint);
    public PlacedObject? FindChest(string id, string areaHint = "") => Find(_chests, id, areaHint);

    private static PlacedObject? Find(List<PlacedObject> list, string id, string areaHint)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (PlacedObject p in list)
            if (p.Id == id && (string.IsNullOrEmpty(areaHint) || p.Area == areaHint)) return p; // a hint is a requirement
        return null;
    }

    /// <summary>The middle cell of a marker's cells in an area (area-local), or null if the area or marker isn't there.</summary>
    public (int X, int Y)? MarkerCell(string area, char marker)
    {
        if (!HasArea(area)) return null;
        IReadOnlyList<(int X, int Y)> cells = Layout.MapOf(area).ExitCells(marker);
        return cells.Count == 0 ? null : cells[cells.Count / 2];
    }
}

/// <summary>
/// Turns an objective into the place it points at. Explicit data (<see cref="ObjectiveDef.Aim"/>) wins; otherwise the
/// defaults: TalkTo = where that NPC stands, ReachArea = that area, KillCount = its area filter if it has one,
/// CollectItem = nowhere (items are found, not placed). Null means "nothing to point at".
/// </summary>
public static class ObjectiveTargets
{
    public static ObjectiveTarget? Resolve(ObjectiveDef o, TargetIndex index)
    {
        ObjectiveAim? aim = o.Aim;
        if (aim != null && !aim.IsEmpty) return ResolveExplicit(o, aim, index);
        switch (o.Kind)
        {
            case ObjectiveKind.TalkTo:
                return index.FindNpc(o.Target) is { } npc ? new ObjectiveTarget(npc.Area, (npc.X, npc.Y)) : null;
            case ObjectiveKind.ReachArea:
                return index.HasArea(o.Target) ? new ObjectiveTarget(o.Target) : null;
            case ObjectiveKind.KillCount:
                return index.HasArea(o.Area) ? new ObjectiveTarget(o.Area) : null;
            default:
                return null;
        }
    }

    /// <summary>The area a cell or marker without its own area is in: the objective's area (ReachArea: its target).</summary>
    private static string BaseArea(ObjectiveDef o, ObjectiveAim aim)
        => !string.IsNullOrEmpty(aim.Area) ? aim.Area : o.Kind == ObjectiveKind.ReachArea ? o.Target : o.Area;

    private static ObjectiveTarget? ResolveExplicit(ObjectiveDef o, ObjectiveAim aim, TargetIndex index)
    {
        if (!string.IsNullOrEmpty(aim.Object))
        {
            PlacedObject? p = index.FindNpc(aim.Object, aim.Area) ?? index.FindChest(aim.Object, aim.Area);
            return p == null ? null : new ObjectiveTarget(p.Area, (p.X, p.Y));
        }
        string area = BaseArea(o, aim);
        if (!index.HasArea(area)) return null;
        if (!string.IsNullOrEmpty(aim.Marker))
            return index.MarkerCell(area, aim.Marker[0]) is { } m ? new ObjectiveTarget(area, m) : null;
        if (aim.HasCell) return new ObjectiveTarget(area, (aim.X!.Value, aim.Y!.Value));
        return new ObjectiveTarget(area);
    }

    /// <summary>Problems with the explicit aims of the quests, against the world: unresolvable objects, markers, cells and areas.</summary>
    public static List<string> Validate(IReadOnlyList<QuestDef> quests, TargetIndex index)
    {
        var errors = new List<string>();
        foreach (QuestDef q in quests)
            for (int i = 0; i < q.Objectives.Count; i++)
            {
                ObjectiveDef o = q.Objectives[i];
                ObjectiveAim? aim = o.Aim;
                if (aim == null || aim.IsEmpty) continue;
                string w = $"quest {q.Id} objective {i + 1} target";
                if (!string.IsNullOrEmpty(aim.Area) && !index.HasArea(aim.Area)) { errors.Add($"{w}: area '{aim.Area}' doesn't exist."); continue; }
                string area = BaseArea(o, aim);
                if (string.IsNullOrEmpty(aim.Object) && !index.HasArea(area))
                {
                    errors.Add($"{w}: no area to look in (set a target area).");
                    continue;
                }
                if (!string.IsNullOrEmpty(aim.Object) && Resolve(o, index) == null)
                    errors.Add($"{w}: no NPC or chest '{aim.Object}' stands" + (string.IsNullOrEmpty(aim.Area) ? " anywhere." : $" in '{aim.Area}'."));
                else if (!string.IsNullOrEmpty(aim.Marker) && string.IsNullOrEmpty(aim.Object) && Resolve(o, index) == null)
                    errors.Add($"{w}: marker '{aim.Marker}' is not in the map of '{area}'.");
                else if (aim.HasCell && string.IsNullOrEmpty(aim.Object) && string.IsNullOrEmpty(aim.Marker)
                         && !index.Layout.MapOf(area).InBounds(aim.X!.Value, aim.Y!.Value))
                    errors.Add($"{w}: cell ({aim.X},{aim.Y}) is outside the map of '{area}'.");
            }
        return errors;
    }
}
