using System;
using System.Collections.Generic;

namespace Game.Core.World;

/// <summary>
/// What carries the player along a <see cref="TravelRouteDef"/>. Only changes the words on the prompt and the travel
/// card; a cart, a ferry or a caravan is just another value and a route that uses it.
/// </summary>
public enum TravelVehicle
{
    Boat = 0,
    Cart = 1,
}

/// <summary>
/// One end of a route: the cells of map marker <see cref="Marker"/> ('1'..'9') in area <see cref="Area"/>. Pressing E
/// on the marker travels to the other end; arriving puts the player on the marker's middle cell (like a door, so
/// nothing fires until E is pressed again).
/// </summary>
public sealed record TravelStop(string Area, char Marker)
{
    public override string ToString() => $"{Area}/{Marker}";
}

/// <summary>
/// A two-way commute between two areas that aren't joined on the map (travel layer 2): a boat between docks, later a cart
/// between stops. <see cref="TravelTime"/> is how long the travel card stays up, in seconds (it hides the load).
/// <see cref="Cost"/> is reserved for a fare and not charged yet (0 = free).
/// </summary>
public sealed record TravelRouteDef(string Id, TravelStop A, TravelStop B, TravelVehicle Vehicle = TravelVehicle.Boat,
    float TravelTime = TravelRoutes.DefaultTime, int Cost = 0)
{
    /// <summary>True if one of the route's stops is <paramref name="marker"/> in <paramref name="area"/>.</summary>
    public bool Serves(string area, char marker) => Is(A, area, marker) || Is(B, area, marker);

    /// <summary>The other end, seen from the stop <paramref name="marker"/> in <paramref name="area"/>; null if it isn't a stop.</summary>
    public TravelStop? Destination(string area, char marker)
        => Is(A, area, marker) ? B : Is(B, area, marker) ? A : null;

    private static bool Is(TravelStop s, string area, char marker) => s.Area == area && s.Marker == marker;
}

/// <summary>Route lookup, travel resolution, the card's timing and wording, and validation. Engine-free.</summary>
public static class TravelRoutes
{
    public const float DefaultTime = 2.5f;
    public const float MinTime = 1f;
    public const float MaxTime = 10f;

    /// <summary>The route with a stop at <paramref name="marker"/> in <paramref name="area"/>, or null.</summary>
    public static TravelRouteDef? RouteAt(IEnumerable<TravelRouteDef> routes, string area, char marker)
    {
        foreach (TravelRouteDef r in routes)
            if (r.Serves(area, marker)) return r;
        return null;
    }

    /// <summary>
    /// The travel that happens when the player presses E on <paramref name="marker"/> in <paramref name="fromArea"/>:
    /// the route, the stop at the other end and the cell there to put the player on (the stop marker's middle cell).
    /// Null if the marker is not a stop, or the other end's map or marker is unusable.
    /// </summary>
    public static (TravelRouteDef Route, TravelStop To, (int X, int Y) Arrival)? Resolve(IEnumerable<TravelRouteDef> routes,
        Func<string, MapData?> maps, string fromArea, char marker)
    {
        if (RouteAt(routes, fromArea, marker) is not { } route || route.Destination(fromArea, marker) is not { } to) return null;
        if (maps(to.Area) is not { } map) return null;
        return AreaTransitions.ArrivalCell(map, to.Marker, ExitUse.Interact) is { } cell ? (route, to, cell) : null;
    }

    /// <summary>How long the travel card is up: the route's time, clamped to <see cref="MinTime"/>..<see cref="MaxTime"/>.</summary>
    public static float CardSeconds(TravelRouteDef route)
        => float.IsFinite(route.TravelTime) ? Math.Clamp(route.TravelTime, MinTime, MaxTime) : DefaultTime;

    /// <summary>
    /// The travel sequence: fade to black, the card over black (the area swap happens as the card appears, hidden by it),
    /// fade back in. The three parts add up to <see cref="CardSeconds"/>; <paramref name="fade"/> is the length of
    /// each fade (shortened if the trip is too short for both).
    /// </summary>
    public static (float FadeOut, float Hold, float FadeIn) Timing(TravelRouteDef route, float fade = 0.4f)
    {
        float total = CardSeconds(route);
        float f = Math.Clamp(fade, 0f, total / 3f);
        return (f, total - 2f * f, f);
    }

    /// <summary>The verb for a vehicle, e.g. "Sailing".</summary>
    public static string Verb(TravelVehicle vehicle) => vehicle switch
    {
        TravelVehicle.Boat => "Sailing",
        TravelVehicle.Cart => "Riding",
        _ => "Travelling",
    };

    /// <summary>The card shown during the trip, e.g. "Sailing to The Harbor…".</summary>
    public static string CardText(TravelVehicle vehicle, string destination) => $"{Verb(vehicle)} to {destination}\u2026";

    /// <summary>The prompt over a stop, e.g. "[E] Sail to The Harbor".</summary>
    public static string PromptText(TravelVehicle vehicle, string destination) => vehicle switch
    {
        TravelVehicle.Boat => $"[E] Sail to {destination}",
        TravelVehicle.Cart => $"[E] Ride to {destination}",
        _ => $"[E] Travel to {destination}",
    };

    /// <summary>
    /// Problems with the routes: missing or duplicate ids, stops in unknown areas, markers that aren't 1-9, missing from
    /// the map or not walkable, a stop shared by two routes or by an exit of its area, both ends in one area, a boat stop
    /// away from the water (not on a deck or next to water), and a time or cost out of range.
    /// <paramref name="mapOf"/> returns an area's parsed map (or null if it can't be loaded).
    /// </summary>
    public static List<string> Validate(IReadOnlyList<TravelRouteDef> routes, IReadOnlyList<AreaDef> areas, Func<AreaDef, MapData?> mapOf)
    {
        var errors = new List<string>();
        var byId = new Dictionary<string, AreaDef>();
        foreach (AreaDef a in areas)
            if (!string.IsNullOrEmpty(a.Id)) byId.TryAdd(a.Id, a);
        var ids = new HashSet<string>();
        var stops = new Dictionary<(string, char), string>();
        foreach (TravelRouteDef r in routes)
        {
            string id = string.IsNullOrEmpty(r.Id) ? "(route without id)" : r.Id;
            if (string.IsNullOrEmpty(r.Id)) errors.Add("A travel route has no id.");
            else if (!ids.Add(r.Id)) errors.Add($"Duplicate travel route id '{r.Id}'.");
            if (r.A.Area == r.B.Area) errors.Add($"route {id}: both stops are in '{r.A.Area}'.");
            if (!float.IsFinite(r.TravelTime) || r.TravelTime < MinTime || r.TravelTime > MaxTime)
                errors.Add($"route {id}: travel time {r.TravelTime} s is not {MinTime}-{MaxTime} s.");
            if (r.Cost < 0) errors.Add($"route {id}: cost {r.Cost} is negative.");
            foreach (TravelStop s in new[] { r.A, r.B })
            {
                string where = $"route {id} stop {s.Area}/{s.Marker}";
                (string, char) key = (s.Area ?? "", s.Marker);
                if (!stops.TryAdd(key, id) && stops[key] != id)
                    errors.Add($"{where}: also a stop of route '{stops[key]}' (one route per stop).");
                if (!byId.TryGetValue(s.Area ?? "", out AreaDef? area)) { errors.Add($"{where}: area '{s.Area}' doesn't exist."); continue; }
                if (!MapLegend.IsExit(s.Marker)) { errors.Add($"{where}: marker '{s.Marker}' is not 1-9."); continue; }
                if (area.ExitByMarker(s.Marker) is { } exit) errors.Add($"{where}: marker '{s.Marker}' is also exit '{exit.Name}'.");
                if (mapOf(area) is not { } map) continue; // WorldDef.Validate reports maps that can't be loaded
                if (map.ExitCells(s.Marker).Count == 0) { errors.Add($"{where}: marker '{s.Marker}' is not in the map."); continue; }
                if (AreaTransitions.ArrivalCell(map, s.Marker, ExitUse.Interact) == null) errors.Add($"{where}: marker '{s.Marker}' is not walkable.");
                if (r.Vehicle == TravelVehicle.Boat && !AtWater(map, s.Marker)) errors.Add($"{where}: a boat stop must be on a dock or next to water.");
            }
        }
        return errors;
    }

    /// <summary>True if a cell of the marker is a dock deck or touches water (4-neighbourhood).</summary>
    public static bool AtWater(MapData map, char marker)
    {
        foreach ((int x, int y) in map.ExitCells(marker))
            if (map.IsDeck(x, y) || map.IsWater(x + 1, y) || map.IsWater(x - 1, y) || map.IsWater(x, y + 1) || map.IsWater(x, y - 1))
                return true;
        return false;
    }
}
