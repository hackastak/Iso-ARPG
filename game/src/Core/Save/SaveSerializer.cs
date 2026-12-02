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
    public const int CurrentVersion = 1;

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
        return true;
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
