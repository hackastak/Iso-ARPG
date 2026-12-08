using System.Numerics;
using Game.Core.Combat;

namespace Game.Core.Pointer;

public enum ClickAction
{
    /// <summary>Nothing to do (no intent).</summary>
    None,
    /// <summary>Walk towards <see cref="ClickStep.Goal"/>.</summary>
    Walk,
    /// <summary>In range of the target: stop and attack it (the goal is the target's position).</summary>
    Attack,
    /// <summary>In range of the target: use it like E now (the intent is finished).</summary>
    Interact,
    /// <summary>The intent is finished (arrived, or the target is gone).</summary>
    Done,
    /// <summary>Couldn't get there (the path ran out short of the range): the intent is dropped.</summary>
    GiveUp,
}

public readonly record struct ClickStep(ClickAction Action, Vector2 Goal);

/// <summary>
/// Carries out a <see cref="ClickIntent"/> one physics tick at a time, without knowing about the engine: the adapter says
/// where the player and the target are and whether the nav path has run out, and gets back what to do (walk, attack,
/// interact, done). Ground clicks end on arrival. Attack clicks walk until the target is within the attack range, then
/// attack and stay put (leaving range again only past <see cref="LeaveRangeFactor"/> x the range, so a target at the edge
/// doesn't make the player twitch), until the target is gone. Interact clicks walk until within the target's range, then
/// interact once. A walk whose path has run out short of the goal for <see cref="GiveUpAfter"/> seconds is dropped.
/// </summary>
public sealed class ClickExecutor
{
    /// <summary>Ground clicks count as arrived this close to the point (ground px).</summary>
    public float ArriveRadius { get; set; } = 6f;
    public float LeaveRangeFactor { get; set; } = 1.25f;
    public float GiveUpAfter { get; set; } = 1.0f;
    public float YScale { get; set; } = IsoMath.DefaultYScale;

    public ClickIntent? Current { get; private set; }
    public bool Active => Current != null;
    /// <summary>True while an attack intent is in range (the player stands and swings).</summary>
    public bool InRange { get; private set; }

    private float _range;
    private float _stalled;

    /// <summary>Starts an intent. <paramref name="range"/>: attack reach or interaction range, in ground px (unused for walks).</summary>
    public void Begin(ClickIntent intent, float range)
    {
        Current = intent.Kind == ClickKind.None ? null : intent;
        _range = range;
        InRange = false;
        _stalled = 0f;
    }

    public void Cancel()
    {
        Current = null;
        InRange = false;
        _stalled = 0f;
    }

    /// <param name="player">The player's feet.</param>
    /// <param name="target">The target's feet now, or null if it no longer exists (dead, picked up, opened). Ignored for walks.</param>
    /// <param name="pathExhausted">True when the walk's nav path has been used up (the player is as close as the path gets).</param>
    public ClickStep Step(float dt, Vector2 player, Vector2? target, bool pathExhausted)
    {
        if (Current is not { } c) return new ClickStep(ClickAction.None, player);
        switch (c.Kind)
        {
            case ClickKind.Ground:
            {
                if (Steering.GroundDistance(player, c.Point, YScale) <= ArriveRadius) return Finish(ClickAction.Done, c.Point);
                return Stall(dt, pathExhausted, ClickAction.Done) is { } stop ? stop : new ClickStep(ClickAction.Walk, c.Point);
            }
            case ClickKind.Attack:
            {
                if (target is not { } t) return Finish(ClickAction.Done, player);
                float d = Steering.GroundDistance(player, t, YScale);
                InRange = InRange ? d <= _range * LeaveRangeFactor : d <= _range;
                if (InRange)
                {
                    _stalled = 0f;
                    return new ClickStep(ClickAction.Attack, t);
                }
                return Stall(dt, pathExhausted, ClickAction.GiveUp) is { } stop ? stop : new ClickStep(ClickAction.Walk, t);
            }
            case ClickKind.Interact:
            {
                if (target is not { } t) return Finish(ClickAction.Done, player);
                if (Steering.GroundDistance(player, t, YScale) <= _range) return Finish(ClickAction.Interact, t);
                return Stall(dt, pathExhausted, ClickAction.GiveUp) is { } stop ? stop : new ClickStep(ClickAction.Walk, t);
            }
            default:
                return Finish(ClickAction.Done, player);
        }
    }

    private ClickStep? Stall(float dt, bool pathExhausted, ClickAction whenStuck)
    {
        _stalled = pathExhausted ? _stalled + dt : 0f;
        return _stalled >= GiveUpAfter ? Finish(whenStuck, Vector2.Zero) : null;
    }

    private ClickStep Finish(ClickAction action, Vector2 goal)
    {
        Cancel();
        return new ClickStep(action, goal);
    }
}
