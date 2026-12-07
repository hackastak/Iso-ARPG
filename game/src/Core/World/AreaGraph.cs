using System.Collections.Generic;

namespace Game.Core.World;

/// <summary>How a <see cref="Hop"/> is used.</summary>
public enum HopKind
{
    /// <summary>A seamless outdoor join: just walk across.</summary>
    Seamless = 0,
    /// <summary>A swap exit you leave by walking onto its marker (map edges, an interior's doorway).</summary>
    Edge = 1,
    /// <summary>A building door: stand on the marker and press E.</summary>
    Door = 2,
    /// <summary>A travel stop (a dock or cart stop): stand on the marker and press E.</summary>
    Dock = 3,
}

/// <summary>One step between two areas: the marker <see cref="Marker"/> in area <see cref="From"/> leads to area <see cref="To"/>.</summary>
public sealed record Hop(string From, char Marker, string To, HopKind Kind, string Name);

/// <summary>
/// The areas as a graph: every exit (seamless joins, edges, doors) and every travel route is a two-way link. Used to
/// find the way from one area to another (the objective marker points at the next exit). Engine-free; nothing here
/// is locked, so every link counts.
/// </summary>
public sealed class AreaGraph
{
    private readonly Dictionary<string, List<Hop>> _hops = new();

    public AreaGraph(WorldDef world)
    {
        foreach (AreaDef a in world.Areas)
        {
            if (!_hops.TryGetValue(a.Id, out List<Hop>? list)) _hops[a.Id] = list = new List<Hop>();
            foreach (AreaExitDef e in a.Exits)
            {
                if (world.Find(e.TargetArea) == null) continue;
                HopKind kind = e.Seamless ? HopKind.Seamless : e.Use == ExitUse.Interact ? HopKind.Door : HopKind.Edge;
                list.Add(new Hop(a.Id, e.Marker, e.TargetArea, kind, e.Name));
            }
        }
        foreach (TravelRouteDef r in world.Routes)
        {
            Add(world, r.A, r.B, r.Id);
            Add(world, r.B, r.A, r.Id);
        }
    }

    private void Add(WorldDef world, TravelStop from, TravelStop to, string routeId)
    {
        if (world.Find(from.Area) == null || world.Find(to.Area) == null) return;
        if (!_hops.TryGetValue(from.Area, out List<Hop>? list)) _hops[from.Area] = list = new List<Hop>();
        list.Add(new Hop(from.Area, from.Marker, to.Area, HopKind.Dock, routeId));
    }

    public IReadOnlyList<Hop> HopsFrom(string area) => _hops.TryGetValue(area, out List<Hop>? l) ? l : new List<Hop>();

    /// <summary>
    /// The fewest-hop route from <paramref name="from"/> to <paramref name="to"/> (ties go to the earlier exit in the
    /// area's data). Empty if they are the same area; null if either is unknown or there is no way.
    /// </summary>
    public IReadOnlyList<Hop>? Route(string from, string to)
    {
        if (!_hops.ContainsKey(from) || !_hops.ContainsKey(to)) return null;
        if (from == to) return new List<Hop>();
        var came = new Dictionary<string, Hop>();
        var seen = new HashSet<string> { from };
        var queue = new Queue<string>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            string at = queue.Dequeue();
            foreach (Hop h in HopsFrom(at))
            {
                if (!seen.Add(h.To)) continue;
                came[h.To] = h;
                if (h.To == to)
                {
                    var path = new List<Hop>();
                    for (string cur = to; cur != from; cur = came[cur].From) path.Add(came[cur]);
                    path.Reverse();
                    return path;
                }
                queue.Enqueue(h.To);
            }
        }
        return null;
    }
}
