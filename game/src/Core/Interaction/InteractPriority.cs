using System.Collections.Generic;
using System.Numerics;

namespace Game.Core.Interaction;

public enum InteractTarget { None, Pickup, Door, Npc, Chest }

/// <summary>
/// A nearby NPC or chest that might receive E, with its ground position and its own range. <see cref="Index"/> is the
/// caller's index in the list it built (the NPC list or the chest list).
/// </summary>
public readonly record struct NearbyOption(InteractTarget Kind, int Index, Vector2 Position, float Range);

/// <summary>
/// Who gets the Interact key (E) when several things are in reach: an item on the ground first (E takes it), then the
/// door or travel stop the player is standing on, then the nearest NPC or closed chest. Each handler yields to the ones
/// above it, so the order the nodes receive the key in doesn't matter.
/// </summary>
public static class InteractPriority
{
    public static InteractTarget Choose(bool pickupInReach, bool onDoorOrStop, InteractTarget nearby) =>
        pickupInReach ? InteractTarget.Pickup
        : onDoorOrStop ? InteractTarget.Door
        : nearby is InteractTarget.Npc or InteractTarget.Chest ? nearby
        : InteractTarget.None;

    /// <summary>Distance on the ground plane between two screen points (undoes the 2:1 squash of the y axis).</summary>
    public static float GroundDistance(Vector2 a, Vector2 b)
    {
        Vector2 d = a - b;
        return new Vector2(d.X, d.Y * 2f).Length();
    }

    /// <summary>The index of the closest candidate within its own range of <paramref name="feet"/>, or -1.</summary>
    public static int Nearest(Vector2 feet, IReadOnlyList<(Vector2 Position, float Range)> candidates)
    {
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            float d = GroundDistance(feet, candidates[i].Position);
            if (d <= candidates[i].Range && d < bestDist)
            {
                best = i;
                bestDist = d;
            }
        }
        return best;
    }

    /// <summary>The nearest NPC or chest in its own range, or null.</summary>
    public static NearbyOption? PickNearby(Vector2 feet, IReadOnlyList<NearbyOption> options)
    {
        if (options == null || options.Count == 0) return null;
        var spots = new (Vector2, float)[options.Count];
        for (int i = 0; i < options.Count; i++) spots[i] = (options[i].Position, options[i].Range);
        int iBest = Nearest(feet, spots);
        return iBest < 0 ? null : options[iBest];
    }
}
