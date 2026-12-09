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
    /// 9: placed camps (<see cref="SaveGameData.Camps"/>). 8: the hunger meter (<see cref="PlayerSaveData.HungerFraction"/>). 7: item rarity and rolled affixes per item instance. 6: the tracked quest. 5: opened world objects (chests). 4: dialogue flags. 3: quest state. 2: current area and per-area world state. Older saves load and are migrated by
    /// <see cref="Migrate"/>.
    /// </summary>
    public const int CurrentVersion = 9;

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
        data.Player.EquipmentRolls ??= new Dictionary<string, ItemRollSaveData>();
        data.World ??= new Dictionary<string, AreaSaveData>();
        data.Area ??= "";
        data.Quests ??= new List<QuestSaveData>();
        data.Flags ??= new List<string>();
        data.Objects ??= new Dictionary<string, ObjectSaveData>();
        data.TrackedQuest ??= "";
        data.Camps ??= new List<CampSaveData>();
        return true;
    }

    /// <summary>
    /// Brings a parsed save up to <see cref="CurrentVersion"/>. v1 (player only, one level) becomes a v2 save in
    /// <paramref name="startArea"/> (where the old single map now lives) with no world state, which is exactly how v1
    /// loaded: every enemy back, nothing on the ground. v2 becomes v3 with no quests started (quests that start on
    /// entering an area then start the next time the player enters it); v3 becomes v4 with no flags set; v4 becomes v5 with no objects opened; v5 becomes v6 with no quest tracked (the first active one is tracked on load); v6 becomes v7 with every item plain (Common: no rolls); v7 becomes v8 with the hunger meter full; v8 becomes v9 with no camps set up. Also repairs a v2 save whose area no longer exists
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
        data.Camps ??= new List<CampSaveData>();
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
        if (data.Version < 7)
        {
            notes.Add($"Migrated a v{data.Version} save to v7: existing items are Common (no rarity or affixes).");
            data.Player ??= new PlayerSaveData();
            data.Player.EquipmentRolls = new Dictionary<string, ItemRollSaveData>();
            foreach (SlotSaveData? slot in data.Player.Inventory ?? new List<SlotSaveData>())
                if (slot != null) slot.Roll = null;
            foreach (AreaSaveData? area in data.World.Values)
                foreach (GroundItemSaveData? g in area?.GroundItems ?? new List<GroundItemSaveData>())
                    if (g != null) g.Roll = null;
            data.Version = 7;
        }
        if (data.Version < 8)
        {
            notes.Add($"Migrated a v{data.Version} save to v8: hunger starts full.");
            data.Player ??= new PlayerSaveData();
            data.Player.HungerFraction = 1f;
            data.Version = 8;
        }
        if (data.Version < 9)
        {
            notes.Add($"Migrated a v{data.Version} save to v9: no camps set up.");
            data.Camps.Clear();
            data.Version = 9;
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

    /// <summary>A saved hunger fraction made safe: NaN or infinity = full (1), otherwise clamped to 0..1.</summary>
    public static float RepairHungerFraction(float fraction) =>
        float.IsFinite(fraction) ? Math.Clamp(fraction, 0f, 1f) : 1f;

    /// <summary>Copies inventory slots and equipment into <paramref name="into"/> (other fields are left alone).</summary>
    public static PlayerSaveData CaptureLoadout(Inventory inventory, Equipment equipment, PlayerSaveData? into = null)
    {
        PlayerSaveData p = into ?? new PlayerSaveData();
        p.Inventory = new List<SlotSaveData>();
        for (int i = 0; i < inventory.Size; i++)
            if (inventory[i] is { } s)
                p.Inventory.Add(new SlotSaveData { Slot = i, Id = s.ItemId, Count = s.Count, Roll = RollToSave(s.Roll) });
        p.Equipment = new Dictionary<string, string>();
        p.EquipmentRolls = new Dictionary<string, ItemRollSaveData>();
        foreach (KeyValuePair<EquipSlot, ItemStack> kv in equipment.Instances)
        {
            p.Equipment[kv.Key.ToString()] = kv.Value.ItemId;
            if (RollToSave(kv.Value.Roll) is { } roll) p.EquipmentRolls[kv.Key.ToString()] = roll;
        }
        return p;
    }

    /// <summary>An item roll as save data (null for plain items).</summary>
    public static ItemRollSaveData? RollToSave(ItemRoll? roll)
    {
        if (roll == null) return null;
        var data = new ItemRollSaveData { Rarity = roll.RarityId };
        foreach (RolledAffix a in roll.Affixes)
            data.Affixes.Add(new AffixSaveData { Id = a.AffixId, Stat = a.Stat.ToString(), Kind = a.Kind.ToString(), Value = a.Value });
        return data;
    }

    /// <summary>
    /// Turns saved roll data back into an <see cref="ItemRoll"/>. Null data, or a roll with no rarity, gives a plain item.
    /// Affixes with an unknown stat/kind or a non-finite value are skipped (reported in <paramref name="warnings"/>).
    /// </summary>
    public static ItemRoll? RollFromSave(ItemRollSaveData? data, List<string>? warnings = null, string where = "item")
    {
        if (data == null) return null;
        if (string.IsNullOrWhiteSpace(data.Rarity))
        {
            warnings?.Add($"{where}: roll without a rarity; loaded as a plain item.");
            return null;
        }
        var affixes = new List<RolledAffix>();
        foreach (AffixSaveData? a in data.Affixes ?? new List<AffixSaveData>())
        {
            if (a == null) continue;
            if (!Enum.TryParse(a.Stat, ignoreCase: true, out Stats.StatId stat) || !Enum.IsDefined(stat)
                || !Enum.TryParse(a.Kind, ignoreCase: true, out Stats.ModifierKind kind) || !Enum.IsDefined(kind)
                || !float.IsFinite(a.Value))
            {
                warnings?.Add($"{where}: affix '{a.Id}' ({a.Stat} {a.Kind} {a.Value}) is not valid; skipped.");
                continue;
            }
            affixes.Add(new RolledAffix(a.Id ?? "", stat, kind, a.Value));
        }
        return new ItemRoll(data.Rarity, affixes);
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
            ItemRollSaveData? savedRoll = null;
            saved.EquipmentRolls?.TryGetValue(kv.Key, out savedRoll);
            ItemRoll? roll = def.IsEquipment ? RollFromSave(savedRoll, warnings, $"'{def.Id}' in {slot}") : null;
            if (!def.IsEquipment || def.Slot != slot)
            {
                warnings.Add($"'{def.Id}' can't be equipped in {slot}; moved to the inventory.");
                if (inventory.Add(def.Id, 1, roll) > 0) warnings.Add($"No room for '{def.Id}'; dropped.");
                continue;
            }
            equipment.Equip(new ItemStack(def.Id, 1, roll));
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
            ItemRoll? roll = null;
            if (s.Roll != null)
            {
                if (def.IsEquipment) roll = RollFromSave(s.Roll, warnings, $"'{def.Id}' in slot {s.Slot}");
                else warnings.Add($"'{def.Id}' is not equipment; its roll was dropped.");
            }
            if (s.Slot >= 0 && s.Slot < inventory.Size && inventory.IsEmpty(s.Slot))
            {
                int here = Math.Min(count, def.MaxStack);
                inventory.SetSlot(s.Slot, new ItemStack(def.Id, here, roll));
                count -= here;
                if (count > 0) warnings.Add($"'{def.Id}' x{s.Count} exceeds its stack size; the rest was moved.");
            }
            if (count > 0) overflow.Add(new ItemStack(def.Id, count, roll));
        }
        foreach (ItemStack o in overflow)
            if (inventory.Add(o) is int lost and > 0)
                warnings.Add($"No room for {lost} '{o.ItemId}'; dropped.");
        return warnings;
    }
}
