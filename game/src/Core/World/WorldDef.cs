using System;
using System.Collections.Generic;

namespace Game.Core.World;

/// <summary>
/// One exit (also the entrance with the same name) of an area: the map cells marked with <see cref="Marker"/> ('1'..'9')
/// lead to exit <see cref="TargetExit"/> of area <see cref="TargetArea"/>. Arriving through an exit puts the player
/// just inside its marker cells (see <see cref="AreaTransitions.ArrivalCell"/>).
/// <see cref="Seamless"/> links (outdoor neighbours) are not travelled through at all: both areas stay loaded side by
/// side on one grid with the two exits' marker cells on top of each other (see <see cref="WorldLayout"/>). Other links
/// are a hard swap: walking onto the marker unloads this area and builds the target.
/// </summary>
public sealed record AreaExitDef(string Name, char Marker, string TargetArea, string TargetExit, bool Seamless = false,
    ExitUse Use = ExitUse.Walk);

/// <summary>How a swap exit is used.</summary>
public enum ExitUse
{
    /// <summary>Walking onto the marker leaves (map edges, interior doorways).</summary>
    Walk = 0,
    /// <summary>Pressing Interact (E) while standing on the marker leaves: building doors. The marker is the cell in
    /// front of the door, and arriving through this exit puts the player on it (facing nothing, so no bounce).</summary>
    Interact = 1,
}

/// <summary>An area of the open world, engine-free. Its map text comes from the Godot side.</summary>
public sealed record AreaDef(string Id, string DisplayName, IReadOnlyList<AreaExitDef> Exits)
{
    public AreaExitDef? ExitByMarker(char marker)
    {
        foreach (AreaExitDef e in Exits) if (e.Marker == marker) return e;
        return null;
    }

    public AreaExitDef? ExitByName(string name)
    {
        foreach (AreaExitDef e in Exits) if (e.Name == name) return e;
        return null;
    }
}

/// <summary>
/// The areas of the world, the travel routes between them (boats, later carts) and where a new game starts. Chapters
/// (story) are separate and not modelled yet; nothing here locks an area or a route.
/// </summary>
public sealed class WorldDef
{
    private readonly Dictionary<string, AreaDef> _areas = new();
    private readonly List<TravelRouteDef> _routes = new();

    public string StartArea { get; }
    public IReadOnlyCollection<AreaDef> Areas => _areas.Values;
    public IReadOnlyList<TravelRouteDef> Routes => _routes;

    public WorldDef(string startArea, IEnumerable<AreaDef> areas, IEnumerable<TravelRouteDef>? routes = null)
    {
        StartArea = startArea ?? "";
        foreach (AreaDef a in areas)
            if (a != null && !string.IsNullOrEmpty(a.Id)) _areas.TryAdd(a.Id, a);
        if (routes != null)
            foreach (TravelRouteDef r in routes)
                if (r != null) _routes.Add(r);
    }

    /// <summary>The route with a stop at <paramref name="marker"/> in <paramref name="area"/>, or null.</summary>
    public TravelRouteDef? RouteAt(string area, char marker) => TravelRoutes.RouteAt(_routes, area, marker);

    public AreaDef? Find(string? id) => id != null && _areas.TryGetValue(id, out AreaDef? a) ? a : null;

    /// <summary>
    /// Problems with the world data: unknown start area, duplicate ids/exit names/markers, exits to unknown areas or
    /// exits, markers missing from the map, one-way connections (the target exit doesn't lead back), map markers that
    /// are neither an exit nor a stop of one of <paramref name="routes"/>, and the routes' own problems
    /// (<see cref="TravelRoutes.Validate"/>). <paramref name="mapOf"/> returns an area's parsed map (or null if it can't be loaded).
    /// </summary>
    public static List<string> Validate(string startArea, IReadOnlyList<AreaDef> areas, Func<AreaDef, MapData?> mapOf,
        IReadOnlyList<TravelRouteDef>? routes = null)
    {
        routes ??= Array.Empty<TravelRouteDef>();
        var errors = new List<string>();
        var byId = new Dictionary<string, AreaDef>();
        foreach (AreaDef a in areas)
        {
            if (string.IsNullOrEmpty(a.Id)) { errors.Add("An area has no id."); continue; }
            if (!byId.TryAdd(a.Id, a)) errors.Add($"Duplicate area id '{a.Id}'.");
        }
        if (!byId.ContainsKey(startArea ?? "")) errors.Add($"Start area '{startArea}' is not in the world.");

        foreach (AreaDef a in byId.Values)
        {
            MapData? map = mapOf(a);
            if (map == null) errors.Add($"{a.Id}: map can't be loaded.");
            var names = new HashSet<string>();
            var markers = new HashSet<char>();
            foreach (AreaExitDef e in a.Exits)
            {
                string where = $"{a.Id}/{e.Name}";
                if (string.IsNullOrEmpty(e.Name)) errors.Add($"{a.Id}: an exit has no name.");
                else if (!names.Add(e.Name)) errors.Add($"{where}: duplicate exit name.");
                if (!MapLegend.IsExit(e.Marker)) errors.Add($"{where}: marker '{e.Marker}' is not 1-9.");
                else if (!markers.Add(e.Marker)) errors.Add($"{where}: marker '{e.Marker}' used twice.");
                else if (map != null && map.ExitCells(e.Marker).Count == 0) errors.Add($"{where}: marker '{e.Marker}' is not in the map.");
                else if (map != null && AreaTransitions.ArrivalCell(map, e.Marker, e.Use) == null)
                    errors.Add(e.Use == ExitUse.Interact ? $"{where}: door marker '{e.Marker}' is not walkable."
                                                         : $"{where}: no walkable cell next to marker '{e.Marker}'.");
                else if (map != null && e.Use == ExitUse.Interact && !AreaTransitions.TouchesBuilding(map, e.Marker))
                    errors.Add($"{where}: door marker '{e.Marker}' is not next to a building (a large object).");
                if (e.Seamless && e.Use == ExitUse.Interact) errors.Add($"{where}: a door (Use = Interact) can't be seamless.");

                if (!byId.TryGetValue(e.TargetArea ?? "", out AreaDef? target)) { errors.Add($"{where}: target area '{e.TargetArea}' doesn't exist."); continue; }
                AreaExitDef? back = target.ExitByName(e.TargetExit ?? "");
                if (back == null) errors.Add($"{where}: target exit '{e.TargetArea}/{e.TargetExit}' doesn't exist.");
                else if (back.TargetArea != a.Id || back.TargetExit != e.Name)
                    errors.Add($"{where}: '{e.TargetArea}/{e.TargetExit}' doesn't lead back here (one-way connection).");
                else if (back.Seamless != e.Seamless)
                    errors.Add($"{where}: seamless on one side of the link only ('{e.TargetArea}/{e.TargetExit}').");
            }
            if (map != null)
                foreach (char m in map.ExitMarkers)
                    if (!markers.Contains(m) && TravelRoutes.RouteAt(routes, a.Id, m) == null)
                        errors.Add($"{a.Id}: map marker '{m}' has no exit in the area data and is not a travel stop.");
        }
        errors.AddRange(TravelRoutes.Validate(routes, areas, mapOf));
        return errors;
    }
}
