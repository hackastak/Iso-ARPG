using System;
using System.Collections.Generic;

namespace Game.Core.Npcs;

/// <summary>A non-hostile character: stable id (also what the TalkedTo event and TalkTo objectives use), name and dialogue id.</summary>
public sealed record NpcDef(string Id, string DisplayName, string DialogueId);

/// <summary>An NPC standing on a floor cell of an area (area-local cell, like the map's own cells). Facing is 0 E, 1 SE, 2 S ... 7 NE.</summary>
public sealed record NpcPlacement(string NpcId, int X, int Y, int Facing = 3);

public static class NpcValidation
{
    /// <summary>
    /// Errors in the NPC definitions and in where they stand. <paramref name="placements"/> maps an area id to its NPCs;
    /// <paramref name="mapOf"/> gives that area's map (null = skip the cell checks).
    /// </summary>
    public static List<string> Validate(IReadOnlyList<NpcDef> npcs, IReadOnlyDictionary<string, IReadOnlyList<NpcPlacement>> placements,
        Func<string, bool>? dialogueExists = null, Func<string, MapData?>? mapOf = null)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (NpcDef n in npcs)
        {
            if (string.IsNullOrWhiteSpace(n.Id)) { errors.Add("An NPC has no id."); continue; }
            if (!ids.Add(n.Id)) errors.Add($"Duplicate NPC id '{n.Id}'.");
            if (string.IsNullOrWhiteSpace(n.DisplayName)) errors.Add($"npc {n.Id}: no display name.");
            if (string.IsNullOrWhiteSpace(n.DialogueId)) errors.Add($"npc {n.Id}: no dialogue.");
            else if (dialogueExists != null && !dialogueExists(n.DialogueId)) errors.Add($"npc {n.Id}: dialogue '{n.DialogueId}' doesn't exist.");
        }
        foreach ((string area, IReadOnlyList<NpcPlacement> list) in placements)
        {
            MapData? map = mapOf?.Invoke(area);
            var cells = new HashSet<(int, int)>();
            foreach (NpcPlacement p in list)
            {
                string w = $"area {area}: npc '{p.NpcId}' at ({p.X},{p.Y})";
                if (!ids.Contains(p.NpcId)) errors.Add($"{w}: unknown NPC.");
                if (!cells.Add((p.X, p.Y))) errors.Add($"{w}: another NPC stands on the same cell.");
                if (p.Facing is < 0 or > 7) errors.Add($"{w}: facing {p.Facing} must be 0-7.");
                if (map != null && !(map.InBounds(p.X, p.Y) && MapLegend.IsFloor(map.GlyphAt(p.X, p.Y))))
                    errors.Add($"{w}: the cell is not plain floor (a wall, prop, marker, spawn, water or void is there).");
            }
        }
        return errors;
    }
}
