using System;
using System.Collections.Generic;
using System.Text.Json;
using Game.Core.Items;

namespace Game.Core.Save;

/// <summary>
/// JSON save format (System.Text.Json, camelCase, indented) plus capture/restore of a player's inventory and
/// equipment. Engine-free: the Godot <c>SaveGame</c> node only reads/writes the text at user://.
/// Restoring is forgiving: unknown item ids, bad counts or slots are skipped or repaired and reported as warnings,
/// so an old save still loads after items are renamed or removed.
/// </summary>
public static class SaveSerializer
{
    /// <summary>
    /// 6: the tracked quest. 5: opened world objects (chests). 4: dialogue flags. 3: quest state. 2: current area and per-area world state. Older saves load and are migrated by
    /// <see cref="Migrate"/>.
    /// </summary>
    public const int CurrentVersion = 6;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string ToJson(SaveGameData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return JsonSerializer.Serialize(data, Options);
    }

    /// <summary>Parses a save. False (with a reason) for broken JSON or a save from a newer version.</summary>
    public static bool TryFromJson(string json, out SaveGameData? data, out string error)
    {
        data = null;
        error = "";
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Save file is empty.";
            return false;
        }
        try
        {
            data = JsonSerializer.Deserialize<SaveGameData>(json, Options);
        }
        catch (JsonException e)
        {
            error = $"Save file is not valid JSON: {e.Message}";
            return false;
        }
        if (data == null)
        {
            error = "Save file is empty.";
            return false;
        }
        if (data.Version > CurrentVersion || data.Version < 1)
        {
            error = $"Save version {data.Version} is not supported (this build reads 1..{CurrentVersion}).";
            data = null;
            return false;
        }
        data.Player ??= new PlayerSaveData();
        data.Player.Inventory ??= new List<SlotSaveData>();
        data.Player.Equipment ??= new Dictionary<string, string>();
        data.World ??= new Dictionary<string, AreaSaveData>();
        data.Area ??= "";
        data.Quests ??= new List<QuestSaveData>();
        data.Flags ??= new List<string>();
        data.Objects ??= new Dictionary<string, ObjectSaveData>();
        data.TrackedQuest ??= "";
        return true;
    }

    /// <summary>
    /// Brings a parsed save up to <see cref="CurrentVersion"/>. v1 (player only, one level) becomes a v2 save in
    /// <paramref name="startArea"/> (where the old single map now lives) with no world state, which is exactly how v1
    /// loaded: every enemy back, nothing on the ground. v2 becomes v3 with no quests started (quests that start on
    /// entering an area then start the next time the player enters it); v3 becomes v4 with no flags set; v4 becomes v5 with no objects opened; v5 becomes v6 with no quest tracked (the first active one is tracked on load). Also repairs a v2 save whose area no longer exists
    /// (<paramref name="areaExists"/>): it moves to the start area and the position is dropped (NaN) so the caller
    /// places the player at that map's start. Returns what was changed, for the log.
    /// </summary>
    public static List<string> Migrate(SaveGameData data, string startArea, Func<string, bool>? areaExists = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        var notes = new List<string>();
        data.World ??= new Dictionary<string, AreaSaveData>();
        data.Quests ??= new List<QuestSaveData>();
        data.Flags ??= new List<string>();
        data.Objects ??= new Dictionary<string, ObjectSaveData>();
        data.TrackedQuest ??= "";
        if (data.Version < 2)
        {
            notes.Add($"Migrated a v{data.Version} save: area set to '{startArea}', no world state.");
            data.Area = startArea;
            data.World.Clear();
            data.Version = 2;
        }
        if (data.Version < 3)
        {
            notes.Add($"Migrated a v{data.Version} save to v3: no quests started.");
            data.Quests.Clear();
            data.Version = 3;
        }
        if (data.Version < 4)
        {
            notes.Add($"Migrated a v{data.Version} save to v4: no dialogue flags set.");
            data.Flags.Clear();
            data.Version = 4;
        }
        if (data.Version < 5)
        {
            notes.Add($"Migrated a v{data.Version} save to v5: no world objects opened.");
            data.Objects.Clear();
            data.Version = 5;
        }
        if (data.Version < 6)
        {
            notes.Add($"Migrated a v{data.Version} save to v6: no tracked quest (the first active quest is tracked).");
            data.TrackedQuest = "";
            data.Version = 6;
        }
        if (string.IsNullOrEmpty(data.Area))
        {
            notes.Add($"Save had no area; using '{startArea}'.");
            data.Area = startArea;
        }
        if (areaExists != null && !areaExists(data.Area))
        {
            notes.Add($"Area '{data.Area}' no longer exists; starting in '{startArea}' at its start.");
            data.Area = startArea;
            data.Player.X = float.NaN;
            data.Player.Y = float.NaN;
        }
        return notes;
    }

    /// <summary>Copies inventory slots and equipment into <paramref name="into"/> (other fields are left alone).</summary>
    public static PlayerSaveData CaptureLoadout(Inventory inventory, Equipment equipment, PlayerSaveData? into = null)
    {
        PlayerSaveData p = into ?? new PlayerSaveData();
        p.Inventory = new List<SlotSaveData>();
        for (int i = 0; i < inventory.Size; i++)
            if (inventory[i] is { } s)
                p.Inventory.Add(new SlotSaveData { Slot = i, Id = s.ItemId, Count = s.Count });
        p.Equipment = new Dictionary<string, string>();
        foreach (KeyValuePair<EquipSlot, string> kv in equipment.Items)
            p.Equipment[kv.Key.ToString()] = kv.Value;
        return p;
    }

    /// <summary>
    /// Replaces the contents of <paramref name="inventory"/> and <paramref name="equipment"/> with the saved ones.
    /// Returns warnings for anything that had to be skipped or moved.
    /// </summary>
    public static List<string> RestoreLoadout(PlayerSaveData saved, Inventory inventory, Equipment equipment)
    {
        ArgumentNullException.ThrowIfNull(saved);
        var warnings = new List<string>();
        ItemCatalog catalog = inventory.Catalog;
        inventory.Clear();
        equipment.Clear();

        foreach (KeyValuePair<string, string> kv in saved.Equipment ?? new Dictionary<string, string>())
        {
            if (!Enum.TryParse(kv.Key, ignoreCase: true, out EquipSlot slot) || slot == EquipSlot.None)
            {
                warnings.Add($"Unknown equip slot '{kv.Key}' skipped.");
                continue;
            }
            if (!catalog.TryGet(kv.Value, out ItemDef def))
            {
                warnings.Add($"Unknown item '{kv.Value}' in {slot} skipped.");
                continue;
            }
            if (!def.IsEquipment || def.Slot != slot)
            {
                warnings.Add($"'{def.Id}' can't be equipped in {slot}; moved to the inventory.");
                if (inventory.Add(def.Id, 1) > 0) warnings.Add($"No room for '{def.Id}'; dropped.");
                continue;
            }
            equipment.Equip(def.Id);
        }

        var overflow = new List<ItemStack>();
        foreach (SlotSaveData s in saved.Inventory ?? new List<SlotSaveData>())
        {
            if (s == null) continue;
            if (!catalog.TryGet(s.Id, out ItemDef def))
            {
                warnings.Add($"Unknown item '{s.Id}' skipped.");
                continue;
            }
            if (s.Count < 1) continue;
            int count = s.Count;
            if (s.Slot >= 0 && s.Slot < inventory.Size && inventory.IsEmpty(s.Slot))
            {
                int here = Math.Min(count, def.MaxStack);
                inventory.SetSlot(s.Slot, new ItemStack(def.Id, here));
                count -= here;
                if (count > 0) warnings.Add($"'{def.Id}' x{s.Count} exceeds its stack size; the rest was moved.");
            }
            if (count > 0) overflow.Add(new ItemStack(def.Id, count));
        }
        foreach (ItemStack o in overflow)
            if (inventory.Add(o.ItemId, o.Count) is int lost and > 0)
                warnings.Add($"No room for {lost} '{o.ItemId}'; dropped.");
        return warnings;
    }
}
