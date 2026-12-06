using System.Collections.Generic;
using System.Numerics;

namespace Game.Core.Interaction;

public enum InteractTarget { None, Pickup, Door, Npc }

/// <summary>
/// Who gets the Interact key (E) when several things are in reach: an item on the ground first (E takes it), then the
/// door or travel stop the player is standing on, then a nearby NPC. Each handler yields to the ones above it, so the order
/// the nodes receive the key in doesn't matter.
/// </summary>
public static class InteractPriority
{
    public static InteractTarget Choose(bool pickupInReach, bool onDoorOrStop, bool npcInRange) =>
        pickupInReach ? InteractTarget.Pickup
        : onDoorOrStop ? InteractTarget.Door
        : npcInRange ? InteractTarget.Npc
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
}
