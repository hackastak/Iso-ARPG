using System.Collections.Generic;

namespace Game.Core.Save;

/// <summary>
/// Everything a save file holds. Plain properties so System.Text.Json can read/write it; see
/// <see cref="SaveSerializer"/> for the format and versioning. Items are stored by id, plus (v7+) an optional
/// <see cref="ItemRollSaveData"/> with the instance's rarity and rolled affixes; a missing roll is a plain (Common) item.
/// The player's hunger is saved as a fraction (v8+). Placed camps are saved by area and area-local position (v9+).
/// </summary>
public sealed class SaveGameData
{
    /// <summary>Format version; bump <see cref="SaveSerializer.CurrentVersion"/> when the shape changes.</summary>
    public int Version { get; set; } = SaveSerializer.CurrentVersion;
    /// <summary>ISO-8601 UTC time the save was written (informational).</summary>
    public string SavedAtUtc { get; set; } = "";
    /// <summary>Scene the save was made in (informational).</summary>
    public string Level { get; set; } = "";
    /// <summary>Area id the player is in (v2+). Empty in v1 saves; migrated to the world's start area.</summary>
    public string Area { get; set; } = "";
    /// <summary>Player position and loadout. X/Y are world pixels in <see cref="Area"/>.</summary>
    public PlayerSaveData Player { get; set; } = new();
    /// <summary>Per-area state by area id (v2+): defeated enemies, items on the ground, visited.</summary>
    public Dictionary<string, AreaSaveData> World { get; set; } = new();
    /// <summary>Started quests (v3+): active and completed, with objective progress. Empty in older saves.</summary>
    public List<QuestSaveData> Quests { get; set; } = new();
    /// <summary>Names of the dialogue flags that are set (v4+).</summary>
    public List<string> Flags { get; set; } = new();
    /// <summary>Persistent world objects by <c>areaId/objectId</c> (v5+): opened chests today.</summary>
    public Dictionary<string, ObjectSaveData> Objects { get; set; } = new();
    /// <summary>Id of the quest the player is tracking (v6+); empty = none (older saves; the first active quest is tracked on load).</summary>
    public string TrackedQuest { get; set; } = "";
    /// <summary>Camps the player has set up (v9+), each in an area's own pixel coordinates. Today at most one (placing again moves it).
    /// Empty in older saves.</summary>
    public List<CampSaveData> Camps { get; set; } = new();
}

/// <summary>A placed camp (v9+): the area id and the position in that area's own pixel coordinates.</summary>
public sealed class CampSaveData
{
    public string Area { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
}

public sealed class QuestSaveData
{
    public const string ActiveStatus = "active";
    public const string CompletedStatus = "completed";

    public string Id { get; set; } = "";
    /// <summary><see cref="ActiveStatus"/> or <see cref="CompletedStatus"/>.</summary>
    public string Status { get; set; } = ActiveStatus;
    /// <summary>Progress per objective, in the quest's objective order.</summary>
    public List<int> Progress { get; set; } = new();
}

public sealed class AreaSaveData
{
    public bool Visited { get; set; }
    /// <summary>Spawn keys ("x,y" map cells) of enemies that were defeated.</summary>
    public List<string> DefeatedEnemies { get; set; } = new();
    public List<GroundItemSaveData> GroundItems { get; set; } = new();
}

public sealed class GroundItemSaveData
{
    public string Id { get; set; } = "";
    public int Count { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    /// <summary>Rarity and affixes (v7+); null = a plain (Common) item.</summary>
    public ItemRollSaveData? Roll { get; set; }
}

/// <summary>The rolled part of one item instance (v7+): rarity tier id and each affix's exact stat change.</summary>
public sealed class ItemRollSaveData
{
    /// <summary>RarityData id, e.g. "magic".</summary>
    public string Rarity { get; set; } = "";
    public List<AffixSaveData> Affixes { get; set; } = new();
}

/// <summary>One rolled affix. Stat and kind are stored by name ("Damage", "Flat") so the numbers survive data retuning.</summary>
public sealed class AffixSaveData
{
    /// <summary>AffixData id (informational; the stat change below is what applies).</summary>
    public string Id { get; set; } = "";
    public string Stat { get; set; } = "";
    public string Kind { get; set; } = "";
    public float Value { get; set; }
}

public sealed class PlayerSaveData
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Health { get; set; }
    /// <summary>
    /// How full the hunger meter is, 0 (empty) to 1 (full) (v8+). A fraction, so retuning the meter's size keeps the
    /// proportion. Older saves migrate to 1 (full); out-of-range or NaN values are repaired when restored.
    /// </summary>
    public float HungerFraction { get; set; } = 1f;
    /// <summary>Occupied inventory slots only.</summary>
    public List<SlotSaveData> Inventory { get; set; } = new();
    /// <summary>Equip slot name (e.g. "MainHand") to item id.</summary>
    public Dictionary<string, string> Equipment { get; set; } = new();
    /// <summary>Equip slot name to the equipped item's roll (v7+). Slots without an entry hold plain (Common) items.</summary>
    public Dictionary<string, ItemRollSaveData> EquipmentRolls { get; set; } = new();
}

public sealed class SlotSaveData
{
    public int Slot { get; set; }
    public string Id { get; set; } = "";
    public int Count { get; set; }
    /// <summary>Rarity and affixes (v7+); null = a plain (Common) item.</summary>
    public ItemRollSaveData? Roll { get; set; }
}

/// <summary>State of one placed world object (a chest, keyed as area id + object id).</summary>
public sealed class ObjectSaveData
{
    public bool Opened { get; set; }
}
