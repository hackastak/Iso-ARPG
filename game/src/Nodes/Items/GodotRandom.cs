using Game.Core.Items;
using Godot;

namespace Game.Nodes.Items;

/// <summary><see cref="IRandomSource"/> backed by Godot's RandomNumberGenerator (randomized per instance).</summary>
public sealed class GodotRandom : IRandomSource
{
    public static readonly GodotRandom Shared = new();

    private readonly RandomNumberGenerator _rng = new();

    public GodotRandom() => _rng.Randomize();

    public float NextFloat()
    {
        float f = _rng.Randf();
        return f >= 1f ? 0.99999994f : f;
    }

    public int NextInt(int minInclusive, int maxInclusive)
        => maxInclusive <= minInclusive ? minInclusive : _rng.RandiRange(minInclusive, maxInclusive);
}
