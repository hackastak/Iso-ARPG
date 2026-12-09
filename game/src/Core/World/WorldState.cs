using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Camp;
using Game.Core.Save;

namespace Game.Core.World;

/// <summary>An item stack lying on the ground of an area. <paramref name="Roll"/> = its rarity and affixes (null = plain).</summary>
public readonly record struct GroundItem(string ItemId, int Count, float X, float Y, Items.ItemRoll? Roll = null);

/// <summary>
/// Persistent state of a placed world object, keyed by <see cref="WorldState.ObjectKey"/> (area id + object id).
/// <see cref="Opened"/> is used by chests today; add fields here later (unique enemies, ...).
/// </summary>
public sealed class ObjectState
{
    public bool Opened { get; set; }
}

/// <summary>What has changed in one area since the world began: defeated enemies, items on the ground, visited.</summary>
public sealed class AreaState
{
    private readonly HashSet<string> _defeated = new();
    private readonly List<GroundItem> _ground = new();

    /// <summary>False until the area has been entered once; its ground items are only known after that.</summary>
    public bool Visited { get; set; }
    public IReadOnlyCollection<string> DefeatedSpawns => _defeated;
    public IReadOnlyList<GroundItem> GroundItems => _ground;

    public bool IsDefeated(string spawnKey) => _defeated.Contains(spawnKey);
    public void MarkDefeated(string spawnKey) => _defeated.Add(spawnKey);

    /// <summary>Replaces the remembered ground items (captured when leaving or saving the area).</summary>
    public void SetGroundItems(IEnumerable<GroundItem> items)
    {
        _ground.Clear();
        foreach (GroundItem g in items)
            if (!string.IsNullOrEmpty(g.ItemId) && g.Count > 0) _ground.Add(g);
    }
}

/// <summary>
/// Run state of the whole world (engine-free): the current area and each area's <see cref="AreaState"/>.
/// Defeated enemies stay defeated (no respawn rule yet); ground items stay where they were dropped.
/// Persistent objects (opened chests, ...) live in <see cref="Object"/>, keyed by area id + object id, and are saved
/// separately from per-area state (save v5). Camps the player set up live in <see cref="Camps"/> (save v9).
/// </summary>
public sealed class WorldState
{
    private readonly Dictionary<string, AreaState> _areas = new();
    private readonly Dictionary<string, ObjectState> _objects = new(StringComparer.Ordinal);
    private readonly List<CampSpot> _camps = new();

    public string CurrentArea { get; set; } = "";
    public IReadOnlyDictionary<string, AreaState> Areas => _areas;
    /// <summary>The camps the player has set up, oldest first.</summary>
    public IReadOnlyList<CampSpot> Camps => _camps;

    /// <summary>The camps in one area.</summary>
    public IEnumerable<CampSpot> CampsIn(string areaId) => _camps.Where(c => c.AreaId == areaId);

    /// <summary>
    /// Sets up a camp. At most <paramref name="maxCamps"/> exist: the oldest ones beyond that are removed (with a limit of 1 the
    /// camp simply moves). Returns the camps that were removed. A spot with no area or a non-finite position is ignored.
    /// </summary>
    public List<CampSpot> PlaceCamp(CampSpot spot, int maxCamps)
    {
        var removed = new List<CampSpot>();
        if (string.IsNullOrEmpty(spot.AreaId) || !float.IsFinite(spot.X) || !float.IsFinite(spot.Y)) return removed;
        _camps.Add(spot);
        int limit = Math.Max(1, maxCamps);
        while (_camps.Count > limit)
        {
            removed.Add(_camps[0]);
            _camps.RemoveAt(0);
        }
        return removed;
    }

    public List<CampSaveData> CampsToSave()
        => _camps.Select(c => new CampSaveData { Area = c.AreaId, X = c.X, Y = c.Y }).ToList();

    /// <summary>Replaces the camps with saved ones (blank areas and non-finite positions are skipped; no limit is applied here).</summary>
    public void LoadCamps(IEnumerable<CampSaveData?>? saved)
    {
        _camps.Clear();
        if (saved == null) return;
        foreach (CampSaveData? c in saved)
            if (c != null && !string.IsNullOrEmpty(c.Area) && float.IsFinite(c.X) && float.IsFinite(c.Y))
                _camps.Add(new CampSpot(c.Area, c.X, c.Y));
    }

    /// <summary>The state of an area, created empty on first use.</summary>
    public AreaState Area(string id)
    {
        if (!_areas.TryGetValue(id, out AreaState? s)) _areas[id] = s = new AreaState();
        return s;
    }

    /// <summary>Stable id of a placed object: "areaId/objectId" (e.g. "harbor/pier_chest").</summary>
    public static string ObjectKey(string areaId, string objectId)
        => string.IsNullOrEmpty(areaId) || string.IsNullOrEmpty(objectId) ? "" : areaId + "/" + objectId;

    /// <summary>The state of a placed object, created empty on first use.</summary>
    public ObjectState Object(string areaId, string objectId)
    {
        string key = ObjectKey(areaId, objectId);
        if (string.IsNullOrEmpty(key)) return new ObjectState();
        if (!_objects.TryGetValue(key, out ObjectState? s)) _objects[key] = s = new ObjectState();
        return s;
    }

    public bool IsOpened(string areaId, string objectId) =>
        _objects.TryGetValue(ObjectKey(areaId, objectId), out ObjectState? s) && s.Opened;

    public void MarkOpened(string areaId, string objectId)
    {
        string key = ObjectKey(areaId, objectId);
        if (string.IsNullOrEmpty(key)) return;
        Object(areaId, objectId).Opened = true;
    }

    /// <summary>Objects whose state is worth saving (currently: those that have been opened).</summary>
    public Dictionary<string, ObjectSaveData> ObjectsToSave()
    {
        var r = new Dictionary<string, ObjectSaveData>();
        foreach ((string key, ObjectState s) in _objects.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (s.Opened) r[key] = new ObjectSaveData { Opened = true };
        return r;
    }

    /// <summary>Replaces object state with a saved one (unknown or blank keys are skipped).</summary>
    public void LoadObjects(Dictionary<string, ObjectSaveData>? saved)
    {
        _objects.Clear();
        if (saved == null) return;
        foreach ((string key, ObjectSaveData? a) in saved)
        {
            if (string.IsNullOrEmpty(key) || a == null || key.IndexOf('/') <= 0) continue;
            _objects[key] = new ObjectState { Opened = a.Opened };
        }
    }

    public Dictionary<string, AreaSaveData> ToSave()
    {
        var r = new Dictionary<string, AreaSaveData>();
        foreach ((string id, AreaState s) in _areas.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            r[id] = new AreaSaveData
            {
                Visited = s.Visited,
                DefeatedEnemies = s.DefeatedSpawns.OrderBy(k => k, StringComparer.Ordinal).ToList(),
                GroundItems = s.GroundItems.Select(g => new GroundItemSaveData
                {
                    Id = g.ItemId, Count = g.Count, X = g.X, Y = g.Y, Roll = SaveSerializer.RollToSave(g.Roll),
                }).ToList(),
            };
        return r;
    }

    public static WorldState FromSave(string currentArea, Dictionary<string, AreaSaveData>? areas,
        Dictionary<string, ObjectSaveData>? objects = null, List<CampSaveData>? camps = null)
    {
        var w = new WorldState { CurrentArea = currentArea ?? "" };
        w.LoadObjects(objects);
        w.LoadCamps(camps);
        if (areas == null) return w;
        foreach ((string id, AreaSaveData a) in areas)
        {
            if (string.IsNullOrEmpty(id) || a == null) continue;
            AreaState s = w.Area(id);
            s.Visited = a.Visited;
            foreach (string k in a.DefeatedEnemies ?? new List<string>()) if (!string.IsNullOrEmpty(k)) s.MarkDefeated(k);
            s.SetGroundItems((a.GroundItems ?? new List<GroundItemSaveData>())
                .Where(g => g != null)
                .Select(g => new GroundItem(g.Id, g.Count, g.X, g.Y, SaveSerializer.RollFromSave(g.Roll))));
        }
        return w;
    }
}
