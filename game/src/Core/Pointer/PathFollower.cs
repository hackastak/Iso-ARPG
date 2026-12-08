using System.Collections.Generic;
using System.Numerics;
using Game.Core.Combat;

namespace Game.Core.Pointer;

/// <summary>
/// Walks along a list of waypoints (a navigation path). Waypoints are consumed when the mover gets within
/// <see cref="WaypointRadius"/> of them (<see cref="FinalRadius"/> for the last), corners are cut a little that way.
/// <see cref="Direction"/> gives the velocity direction in the game's movement convention (full speed horizontally, the
/// vertical squashed onto the ground plane, length at most 1), slowed near the end when <see cref="SlowAtEnd"/> is on so
/// the mover stops where it was told to instead of sliding past. Distances are ground distances (2:1 squash undone).
/// </summary>
public sealed class PathFollower
{
    public float WaypointRadius { get; set; } = 10f;
    public float FinalRadius { get; set; } = 5f;
    public bool SlowAtEnd { get; set; } = true;
    /// <summary>Within this remaining ground distance the speed ramps down to <see cref="MinSpeedFactor"/>.</summary>
    public float SlowRadius { get; set; } = 28f;
    public float MinSpeedFactor { get; set; } = 0.35f;
    public float YScale { get; set; } = IsoMath.DefaultYScale;

    private readonly List<Vector2> _points = new();
    private int _next;

    /// <summary>True once a path was given (even if it has been walked completely).</summary>
    public bool HasPath => _points.Count > 0;

    /// <summary>No path, or every waypoint has been reached.</summary>
    public bool Finished => _next >= _points.Count;

    public int Remaining => _points.Count - _next;

    /// <summary>The final waypoint, if there is a path.</summary>
    public Vector2? Goal => _points.Count > 0 ? _points[^1] : null;

    public void SetPath(IEnumerable<Vector2> points)
    {
        _points.Clear();
        _points.AddRange(points);
        _next = 0;
    }

    public void Clear()
    {
        _points.Clear();
        _next = 0;
    }

    /// <summary>Consumes the waypoints the mover has reached.</summary>
    public void Advance(Vector2 position)
    {
        while (_next < _points.Count)
        {
            float radius = _next == _points.Count - 1 ? FinalRadius : WaypointRadius;
            if (Steering.GroundDistance(position, _points[_next], YScale) > radius) break;
            _next++;
        }
    }

    /// <summary>Ground distance still to walk along the path from <paramref name="position"/>.</summary>
    public float RemainingDistance(Vector2 position)
    {
        if (Finished) return 0f;
        float total = Steering.GroundDistance(position, _points[_next], YScale);
        for (int i = _next + 1; i < _points.Count; i++) total += Steering.GroundDistance(_points[i - 1], _points[i], YScale);
        return total;
    }

    /// <summary>Velocity direction toward the next waypoint (after consuming the reached ones); zero when finished.</summary>
    public Vector2 Direction(Vector2 position)
    {
        Advance(position);
        if (Finished) return Vector2.Zero;
        Vector2 dir = Steering.GroundMoveDirection(position, _points[_next], YScale);
        if (!SlowAtEnd || SlowRadius <= 0f) return dir;
        float rest = RemainingDistance(position);
        if (rest >= SlowRadius) return dir;
        float t = System.Math.Clamp(rest / SlowRadius, 0f, 1f);
        return dir * (MinSpeedFactor + (1f - MinSpeedFactor) * t);
    }
}
