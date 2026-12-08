using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core.Pointer;

/// <summary>What a click can land on. The order is the click priority: smaller things and hostile things win.</summary>
public enum ClickTargetKind
{
    None = 0,
    /// <summary>A living enemy: the click attacks it.</summary>
    Enemy = 1,
    /// <summary>An item on the ground.</summary>
    Pickup = 2,
    Npc = 3,
    Chest = 4,
    /// <summary>A door or travel stop (dock): a floor cell.</summary>
    Door = 5,
}

/// <summary>How a <see cref="ClickTarget"/> is hit-tested.</summary>
public enum ClickShape
{
    /// <summary>A standing thing: the cursor is a hit if it is within <see cref="ClickTarget.Radius"/> of the vertical segment from the feet up <see cref="ClickTarget.Height"/> pixels.</summary>
    Body,
    /// <summary>A floor cell (iso diamond) centred on the feet; <see cref="ClickTarget.Radius"/> is its half width.</summary>
    Cell,
}

/// <summary>Something under the cursor that a click might mean. <see cref="Index"/> is the caller's own index (into its list of enemies, NPCs, ...).</summary>
public readonly record struct ClickTarget(ClickTargetKind Kind, int Index, Vector2 Feet, float Radius, float Height, ClickShape Shape = ClickShape.Body);

public enum ClickKind { None, Ground, Attack, Interact }

/// <summary>What a left click means: walk to a point, attack a target, or walk to a target and use it like E.</summary>
public readonly record struct ClickIntent(ClickKind Kind, ClickTargetKind Target, int Index, Vector2 Point)
{
    public static readonly ClickIntent None = new(ClickKind.None, ClickTargetKind.None, -1, Vector2.Zero);

    /// <summary>The same thing as <paramref name="other"/> (same target, or both walks), ignoring where a walk's point is.</summary>
    public bool SameTargetAs(ClickIntent other) =>
        Kind == other.Kind && Target == other.Target && (Target == ClickTargetKind.None || Index == other.Index);
}

/// <summary>
/// Works out what a left click means. Every candidate whose hit shape contains the cursor is a hit; the winner is the
/// hit with the best priority (see <see cref="ClickTargetKind"/>: enemy, then item, NPC, chest, door/dock), the nearest
/// to the cursor among equals. No hit means "walk to the cursor". Clicks over UI are filtered before this by the caller.
/// </summary>
public static class ClickResolver
{
    public static ClickIntent Resolve(Vector2 cursor, IReadOnlyList<ClickTarget> targets, float yScale = IsoMath.DefaultYScale)
    {
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < targets.Count; i++)
        {
            ClickTarget t = targets[i];
            if (t.Kind == ClickTargetKind.None || !TryHit(t, cursor, yScale, out float dist)) continue;
            if (best >= 0)
            {
                int cmp = ((int)t.Kind).CompareTo((int)targets[best].Kind);
                if (cmp > 0 || (cmp == 0 && dist >= bestDist)) continue;
            }
            best = i;
            bestDist = dist;
        }
        if (best < 0) return new ClickIntent(ClickKind.Ground, ClickTargetKind.None, -1, cursor);
        ClickTarget w = targets[best];
        return new ClickIntent(w.Kind == ClickTargetKind.Enemy ? ClickKind.Attack : ClickKind.Interact, w.Kind, w.Index, w.Feet);
    }

    /// <summary>True if the cursor hits the target; <paramref name="distance"/> is how far from its centre line / centre (smaller = more exactly under the cursor).</summary>
    public static bool TryHit(ClickTarget t, Vector2 cursor, float yScale, out float distance)
    {
        if (t.Shape == ClickShape.Cell)
        {
            Vector2 d = cursor - t.Feet;
            float half = Math.Max(t.Radius, 1e-3f);
            float norm = Math.Abs(d.X) / half + Math.Abs(d.Y) / (half * yScale);
            distance = d.Length();
            return norm <= 1f;
        }
        float top = Math.Max(t.Height, 0f);
        float y = Math.Clamp(cursor.Y, t.Feet.Y - top, t.Feet.Y);
        distance = Vector2.Distance(cursor, new Vector2(t.Feet.X, y));
        return distance <= t.Radius;
    }
}
