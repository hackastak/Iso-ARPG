using System;
using System.Collections.Generic;
using Game.Core.Items;

namespace Game.Core.World;

/// <summary>
/// A chest as data: a stable id (unique; combined with the area id in <see cref="WorldState.ObjectKey"/>), optional
/// fixed items that always drop, an optional loot table, and an optional required item (reserved, unused: opening does
/// not check it yet).
/// </summary>
public sealed record ChestDef(
    string Id,
    string DisplayName,
    IReadOnlyList<ItemStack> FixedItems,
    LootTable? Loot = null,
    string? RequiredItemId = null);

/// <summary>A chest standing on a floor cell of an area (area-local cell, like an NPC placement).</summary>
public sealed record ChestPlacement(string ChestId, int X, int Y);

/// <summary>Resolves what a chest contains: its fixed items plus one roll of its loot table (merged by item id).</summary>
public static class ChestLoot
{
    public static List<ItemStack> Contents(ChestDef def, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(def);
        var list = new List<ItemStack>();
        foreach (ItemStack s in def.FixedItems)
            if (!string.IsNullOrEmpty(s.ItemId) && s.Count > 0) Merge(list, s.ItemId, s.Count);
        if (def.Loot != null)
            foreach (ItemStack s in def.Loot.Roll(rng)) Merge(list, s.ItemId, s.Count);
        return list;
    }

    private static void Merge(List<ItemStack> list, string id, int count)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].ItemId == id) { list[i] = list[i] with { Count = list[i].Count + count }; return; }
        list.Add(new ItemStack(id, count));
    }
}

/// <summary>Opening a chest is a one-shot on the <see cref="WorldState"/>: false if it was already open or the id is bad.</summary>
public static class ChestRules
{
    public static bool TryOpen(WorldState world, string areaId, string chestId)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (string.IsNullOrEmpty(areaId) || string.IsNullOrEmpty(chestId)) return false;
        if (world.IsOpened(areaId, chestId)) return false;
        world.MarkOpened(areaId, chestId);
        return true;
    }
}

/// <summary>Data checks for chests and where they stand (tests, check_scenes.py, and the level at start).</summary>
public static class ChestValidation
{
    public static List<string> Validate(
        IReadOnlyList<ChestDef> chests,
        IReadOnlyDictionary<string, IReadOnlyList<ChestPlacement>> placements,
        Func<string, bool>? itemExists = null,
        Func<string, MapData?>? mapOf = null,
        IReadOnlyDictionary<string, IReadOnlyList<NpcPlacementRef>>? npcs = null)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (ChestDef c in chests)
        {
            if (c == null || string.IsNullOrWhiteSpace(c.Id)) { errors.Add("A chest has no id."); continue; }
            if (!ids.Add(c.Id)) errors.Add($"Duplicate chest id '{c.Id}'.");
            string w = $"chest {c.Id}";
            bool anyLoot = false;
            foreach (ItemStack s in c.FixedItems)
            {
                if (string.IsNullOrWhiteSpace(s.ItemId)) { errors.Add($"{w}: a fixed item has no id."); continue; }
                if (s.Count < 1) errors.Add($"{w}: fixed item '{s.ItemId}' count {s.Count} must be at least 1.");
                if (itemExists != null && !itemExists(s.ItemId)) errors.Add($"{w}: fixed item '{s.ItemId}' doesn't exist.");
                anyLoot = true;
            }
            if (c.Loot != null)
            {
                if (c.Loot.Entries.Count == 0) errors.Add($"{w}: loot table has no entries.");
                foreach (LootEntry e in c.Loot.Entries)
                {
                    if (itemExists != null && !itemExists(e.ItemId)) errors.Add($"{w}: loot item '{e.ItemId}' doesn't exist.");
                    anyLoot = true;
                }
            }
            if (!anyLoot) errors.Add($"{w}: no loot (add fixed items or a loot table).");
            if (!string.IsNullOrEmpty(c.RequiredItemId) && itemExists != null && !itemExists(c.RequiredItemId))
                errors.Add($"{w}: required item '{c.RequiredItemId}' doesn't exist (unused, but the id must be valid).");
        }

        foreach ((string area, IReadOnlyList<ChestPlacement> list) in placements)
        {
            MapData? map = mapOf?.Invoke(area);
            var cells = new HashSet<(int, int)>();
            var npcCells = new HashSet<(int, int)>();
            if (npcs != null && npcs.TryGetValue(area, out IReadOnlyList<NpcPlacementRef>? on))
                foreach (NpcPlacementRef n in on) npcCells.Add((n.X, n.Y));
            foreach (ChestPlacement p in list)
            {
                string w = $"area {area}: chest '{p.ChestId}' at ({p.X},{p.Y})";
                if (!ids.Contains(p.ChestId)) errors.Add($"{w}: unknown chest.");
                if (!cells.Add((p.X, p.Y))) errors.Add($"{w}: another chest stands on the same cell.");
                if (npcCells.Contains((p.X, p.Y))) errors.Add($"{w}: an NPC stands on the same cell.");
                if (map != null && !(map.InBounds(p.X, p.Y) && MapLegend.IsFloor(map.GlyphAt(p.X, p.Y))))
                    errors.Add($"{w}: the cell is not plain floor (a wall, prop, marker, spawn, water or void is there).");
            }
        }
        return errors;
    }
}

/// <summary>Just a cell, so chest validation can share a cell with an NPC without taking a dependency on the NPC type.</summary>
public readonly record struct NpcPlacementRef(int X, int Y);
