using System.Collections.Generic;

namespace Game.Core.Save;

/// <summary>
/// Everything a save file holds. Plain properties so System.Text.Json can read/write it; see
/// <see cref="SaveSerializer"/> for the format and versioning. Items are stored by id only.
/// </summary>
public sealed class SaveGameData
{
    /// <summary>Format version; bump <see cref="SaveSerializer.CurrentVersion"/> when the shape changes.</summary>
    public int Version { get; set; } = SaveSerializer.CurrentVersion;
    /// <summary>ISO-8601 UTC time the save was written (informational).</summary>
    public string SavedAtUtc { get; set; } = "";
    /// <summary>Scene/level the save was made in (informational for now; one level exists).</summary>
    public string Level { get; set; } = "";
    public PlayerSaveData Player { get; set; } = new();
}

public sealed class PlayerSaveData
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Health { get; set; }
    /// <summary>Occupied inventory slots only.</summary>
    public List<SlotSaveData> Inventory { get; set; } = new();
    /// <summary>Equip slot name (e.g. "MainHand") to item id.</summary>
    public Dictionary<string, string> Equipment { get; set; } = new();
}

public sealed class SlotSaveData
{
    public int Slot { get; set; }
    public string Id { get; set; } = "";
    public int Count { get; set; }
}
