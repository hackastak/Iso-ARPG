using System.Collections.Generic;
using System.Numerics;
using Game.Core;
using Game.Core.Combat;
using Game.Core.Pointer;
using Xunit;

namespace Game.Core.Tests;

/// <summary>Mouse aim, click intent priority, path following and click execution (GD-19).</summary>
public class PointerTests
{
    private static Vector2 V(float x, float y) => new(x, y);

    // --- aim ---------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(100, 0, 0)]    // east
    [InlineData(0, 50, 2)]     // straight down the screen on the squashed ground plane: perceived south
    [InlineData(-100, 0, 4)]
    [InlineData(0, -50, 6)]
    [InlineData(100, 50, 1)]   // a 2:1 iso diagonal is a true 45 degrees on the ground: south-east
    [InlineData(-100, 50, 3)]
    [InlineData(-100, -50, 5)]
    [InlineData(100, -50, 7)]
    public void AimDirection_SnapsToTheEightFacings(float dx, float dy, int facing)
    {
        Vector2? aim = AimMath.Direction(V(10, 10), V(10 + dx, 10 + dy));
        Assert.NotNull(aim);
        Assert.Equal(1f, aim!.Value.Length(), 3);
        Assert.Equal(facing, AimMath.FacingIndex(aim.Value, 2));
    }

    [Fact]
    public void AimDirection_KeepsTheExactAngleForTheHitbox()
    {
        // Cursor 100 right and 10 down: ground y is doubled, so (100, 20) perceived, slightly below east, not snapped.
        Vector2 aim = AimMath.Direction(V(0, 0), V(100, 10))!.Value;
        Assert.Equal(0, AimMath.FacingIndex(aim, 2));
        Assert.InRange(aim.Y, 0.15f, 0.22f);
        Assert.NotEqual(IsoMath.DirectionVector(0), aim);
    }

    [Fact]
    public void AimDirection_IsNullInsideTheDeadZone()
    {
        Assert.Null(AimMath.Direction(V(5, 5), V(5, 5)));
        Assert.Null(AimMath.Direction(V(5, 5), V(8, 6)));
        Assert.NotNull(AimMath.Direction(V(5, 5), V(25, 5)));
    }

    [Fact]
    public void Choose_PrefersRequestThenMouseThenFacing()
    {
        Vector2 req = V(0, -1), mouse = V(1, 0);
        Assert.Equal(req, AimMath.Choose(req, mouse, 4));
        Assert.Equal(mouse, AimMath.Choose(null, mouse, 4));
        Assert.Equal(IsoMath.DirectionVector(4), AimMath.Choose(null, null, 4));
    }

    [Fact]
    public void MouseAim_IsOffUntilTheMouseIsUsed_AndLapsesWhenIdle()
    {
        var t = new MouseAimTracker { Timeout = 6f };
        Assert.False(t.Active);
        t.Tick(100f);
        t.Touch();                 // an attack with no mouse activity doesn't switch it on
        Assert.False(t.Active);

        t.Notify();
        Assert.True(t.Active);
        t.Tick(5.9f);
        Assert.True(t.Active);
        t.Tick(0.2f);
        Assert.False(t.Active);    // 6.1 s idle
        t.Notify();
        Assert.True(t.Active);
    }

    [Fact]
    public void MouseAim_AttacksKeepItAlive_ButCantRevive()
    {
        var t = new MouseAimTracker { Timeout = 4f };
        t.Notify();
        for (int i = 0; i < 20; i++)
        {
            t.Tick(1f);
            t.Touch();              // attacking every second at a parked cursor
        }
        Assert.True(t.Active);
        t.Tick(4.5f);
        Assert.False(t.Active);
        t.Touch();                  // too late
        Assert.False(t.Active);
    }

    [Fact]
    public void MouseAim_TimeoutZeroNeverLapses()
    {
        var t = new MouseAimTracker { Timeout = 0f };
        t.Notify();
        t.Tick(10_000f);
        Assert.True(t.Active);
        t.Reset();
        Assert.False(t.Active);
    }

    // --- click priority ----------------------------------------------------------------------------------------

    private static ClickTarget Body(ClickTargetKind k, int i, float x, float y, float r = 20, float h = 50) => new(k, i, V(x, y), r, h);

    [Fact]
    public void Click_OnNothing_WalksToTheCursor()
    {
        ClickIntent c = ClickResolver.Resolve(V(300, 200), new[] { Body(ClickTargetKind.Enemy, 0, 0, 0) });
        Assert.Equal(ClickKind.Ground, c.Kind);
        Assert.Equal(V(300, 200), c.Point);
    }

    [Fact]
    public void Click_OnAnEnemyBody_AttacksIt()
    {
        // The cursor is on the torso, 30 px above the feet: still a hit on the standing capsule.
        ClickIntent c = ClickResolver.Resolve(V(102, 70), new[] { Body(ClickTargetKind.Enemy, 7, 100, 100) });
        Assert.Equal(ClickKind.Attack, c.Kind);
        Assert.Equal(7, c.Index);
        Assert.Equal(V(100, 100), c.Point);
    }

    [Fact]
    public void Click_MissesAboveTheHeadAndBesideTheBody()
    {
        var enemy = new[] { Body(ClickTargetKind.Enemy, 0, 100, 100) };
        Assert.Equal(ClickKind.Ground, ClickResolver.Resolve(V(100, 20), enemy).Kind);   // 80 above the feet, head at 50
        Assert.Equal(ClickKind.Ground, ClickResolver.Resolve(V(130, 80), enemy).Kind);   // 30 to the side, radius 20
    }

    [Fact]
    public void Click_Priority_EnemyThenPickupThenNpcThenChestThenDoor()
    {
        var all = new List<ClickTarget>
        {
            new(ClickTargetKind.Door, 0, V(100, 100), 32, 0, ClickShape.Cell),
            Body(ClickTargetKind.Chest, 1, 100, 100),
            Body(ClickTargetKind.Npc, 2, 100, 100),
            Body(ClickTargetKind.Pickup, 3, 100, 100, 16, 12),
            Body(ClickTargetKind.Enemy, 4, 100, 100),
        };
        var order = new List<ClickTargetKind>();
        Vector2 cursor = V(100, 98);
        while (all.Count > 0)
        {
            ClickIntent c = ClickResolver.Resolve(cursor, all);
            order.Add(c.Target);
            all.RemoveAll(t => t.Kind == c.Target);
        }
        Assert.Equal(new[] { ClickTargetKind.Enemy, ClickTargetKind.Pickup, ClickTargetKind.Npc, ClickTargetKind.Chest, ClickTargetKind.Door }, order);
    }

    [Fact]
    public void Click_AmongEqualKinds_TheNearestToTheCursorWins()
    {
        var two = new[] { Body(ClickTargetKind.Enemy, 0, 100, 100), Body(ClickTargetKind.Enemy, 1, 120, 100) };
        Assert.Equal(1, ClickResolver.Resolve(V(118, 100), two).Index);
        Assert.Equal(0, ClickResolver.Resolve(V(103, 100), two).Index);
    }

    [Fact]
    public void Click_OnADoorCell_UsesTheIsoDiamond()
    {
        var door = new[] { new ClickTarget(ClickTargetKind.Door, 0, V(0, 0), 32, 0, ClickShape.Cell) };
        Assert.Equal(ClickKind.Interact, ResolverKind(V(20, 5), door));    // inside the diamond
        Assert.Equal(ClickKind.Ground, ResolverKind(V(30, 12), door));      // inside the bounding box, outside the diamond
        Assert.Equal(ClickKind.Interact, ResolverKind(V(0, 15), door));
        Assert.Equal(ClickKind.Ground, ResolverKind(V(0, 20), door));
    }

    private static ClickKind ResolverKind(Vector2 cursor, IReadOnlyList<ClickTarget> t) => ClickResolver.Resolve(cursor, t).Kind;

    [Fact]
    public void Click_NpcTargetsWalkAndInteract()
    {
        ClickIntent c = ClickResolver.Resolve(V(50, 40), new[] { Body(ClickTargetKind.Npc, 3, 50, 60) });
        Assert.Equal(ClickKind.Interact, c.Kind);
        Assert.Equal(ClickTargetKind.Npc, c.Target);
        Assert.Equal(3, c.Index);
    }

    [Fact]
    public void ClickIntent_SameTargetIgnoresTheWalkPoint()
    {
        var a = new ClickIntent(ClickKind.Ground, ClickTargetKind.None, -1, V(1, 1));
        var b = new ClickIntent(ClickKind.Ground, ClickTargetKind.None, -1, V(9, 9));
        Assert.True(a.SameTargetAs(b));
        var e1 = new ClickIntent(ClickKind.Attack, ClickTargetKind.Enemy, 1, V(0, 0));
        var e2 = new ClickIntent(ClickKind.Attack, ClickTargetKind.Enemy, 2, V(0, 0));
        Assert.False(e1.SameTargetAs(e2));
        Assert.True(e1.SameTargetAs(e1 with { Point = V(5, 5) }));
    }

    // --- path following ----------------------------------------------------------------------------------------

    [Fact]
    public void GroundMoveDirection_MatchesTheEnemyConvention()
    {
        Vector2 east = Steering.GroundMoveDirection(V(0, 0), V(100, 0));
        Assert.Equal(1f, east.X, 3);
        Assert.Equal(0f, east.Y, 3);
        Vector2 south = Steering.GroundMoveDirection(V(0, 0), V(0, 100));
        Assert.Equal(0f, south.X, 3);
        Assert.Equal(IsoMath.DefaultYScale, south.Y, 3);          // vertical is squashed
        Assert.Equal(Vector2.Zero, Steering.GroundMoveDirection(V(3, 3), V(3, 3)));
    }

    [Fact]
    public void PathFollower_WalksTheWaypointsInOrderAndFinishes()
    {
        var f = new PathFollower { SlowAtEnd = false };
        f.SetPath(new[] { V(100, 0), V(100, 100), V(200, 100) });
        Assert.False(f.Finished);
        Vector2 d = f.Direction(V(0, 0));
        Assert.True(d.X > 0.99f);

        Assert.True(f.Direction(V(100, 0)).Y > 0);                // reached the first corner: now heads down
        Assert.Equal(2, f.Remaining);
        f.Direction(V(100, 100));
        Assert.Equal(1, f.Remaining);
        Assert.Equal(Vector2.Zero, f.Direction(V(200, 100)));      // on the final point
        Assert.True(f.Finished);
        Assert.True(f.HasPath);
    }

    [Fact]
    public void PathFollower_CutsCornersWithinTheWaypointRadius()
    {
        var f = new PathFollower { WaypointRadius = 12f, SlowAtEnd = false };
        f.SetPath(new[] { V(100, 0), V(100, 200) });
        f.Direction(V(90, 0));                                     // 10 px from the corner (< 12): consumed
        Assert.Equal(1, f.Remaining);
    }

    [Fact]
    public void PathFollower_SlowsNearTheEndButNeverBelowTheMinimum()
    {
        var f = new PathFollower { SlowRadius = 40f, MinSpeedFactor = 0.4f, FinalRadius = 3f };
        f.SetPath(new[] { V(200, 0) });
        Assert.Equal(1f, f.Direction(V(0, 0)).Length(), 3);       // far away: full speed
        float mid = f.Direction(V(180, 0)).Length();              // 20 px left of 40
        Assert.InRange(mid, 0.65f, 0.75f);
        float near = f.Direction(V(196, 0)).Length();             // 4 px left
        Assert.InRange(near, 0.4f, 0.5f);
        Assert.Equal(0f, f.Direction(V(199, 0)).Length());        // within the final radius: arrived
    }

    [Fact]
    public void PathFollower_RemainingDistanceIsMeasuredAlongThePath()
    {
        var f = new PathFollower();
        f.SetPath(new[] { V(100, 0), V(100, 100) });             // 100 east, then 100 screen-down = 200 ground px
        Assert.Equal(300f, f.RemainingDistance(V(0, 0)), 1);
        f.Clear();
        Assert.True(f.Finished);
        Assert.Equal(0f, f.RemainingDistance(V(0, 0)));
    }

    [Fact]
    public void PathFollower_WalkingItReachesTheEnd()
    {
        var f = new PathFollower { SlowAtEnd = true };
        f.SetPath(new[] { V(120, 40), V(60, 100), V(240, 100) });
        Vector2 pos = V(0, 0);
        int steps = 0;
        while (!f.Finished && steps++ < 2000)
        {
            Vector2 d = f.Direction(pos);
            pos += d * 220f / 60f;
        }
        Assert.True(f.Finished);
        Assert.True(Steering.GroundDistance(pos, V(240, 100)) < 8f);
    }

    // --- click execution ---------------------------------------------------------------------------------------

    private static ClickIntent Ground(float x, float y) => new(ClickKind.Ground, ClickTargetKind.None, -1, V(x, y));
    private static ClickIntent Attack(int i) => new(ClickKind.Attack, ClickTargetKind.Enemy, i, V(0, 0));
    private static ClickIntent Use(ClickTargetKind k) => new(ClickKind.Interact, k, 0, V(0, 0));

    [Fact]
    public void Executor_GroundClick_WalksThenIsDone()
    {
        var e = new ClickExecutor();
        e.Begin(Ground(100, 0), 0);
        ClickStep s = e.Step(0.016f, V(0, 0), null, false);
        Assert.Equal(ClickAction.Walk, s.Action);
        Assert.Equal(V(100, 0), s.Goal);
        Assert.Equal(ClickAction.Done, e.Step(0.016f, V(97, 0), null, false).Action);
        Assert.False(e.Active);
        Assert.Equal(ClickAction.None, e.Step(0.016f, V(97, 0), null, false).Action);
    }

    [Fact]
    public void Executor_GroundClick_EndsWhenThePathRunsOutShort()
    {
        var e = new ClickExecutor { GiveUpAfter = 0.5f };
        e.Begin(Ground(500, 0), 0);
        Assert.Equal(ClickAction.Walk, e.Step(0.2f, V(300, 0), null, true).Action);
        Assert.Equal(ClickAction.Walk, e.Step(0.2f, V(300, 0), null, true).Action);
        Assert.Equal(ClickAction.Done, e.Step(0.2f, V(300, 0), null, true).Action);   // an unreachable spot: stop at the nearest
    }

    [Fact]
    public void Executor_AttackClick_ClosesInThenAttacksUntilTheTargetIsGone()
    {
        var e = new ClickExecutor();
        e.Begin(Attack(2), range: 40f);
        Assert.Equal(ClickAction.Walk, e.Step(0.016f, V(0, 0), V(200, 0), false).Action);
        ClickStep s = e.Step(0.016f, V(165, 0), V(200, 0), false);     // 35 px: in range
        Assert.Equal(ClickAction.Attack, s.Action);
        Assert.Equal(V(200, 0), s.Goal);
        Assert.True(e.InRange);
        Assert.Equal(ClickAction.Attack, e.Step(0.016f, V(165, 0), V(200, 0), false).Action);
        Assert.Equal(ClickAction.Done, e.Step(0.016f, V(165, 0), null, false).Action);   // it died
        Assert.False(e.Active);
    }

    [Fact]
    public void Executor_AttackClick_HasHysteresisAtTheEdgeOfRange()
    {
        var e = new ClickExecutor { LeaveRangeFactor = 1.25f };
        e.Begin(Attack(0), 40f);
        Assert.Equal(ClickAction.Attack, e.Step(0.016f, V(0, 0), V(38, 0), false).Action);
        Assert.Equal(ClickAction.Attack, e.Step(0.016f, V(0, 0), V(48, 0), false).Action);   // 48 < 50: still attacking
        Assert.Equal(ClickAction.Walk, e.Step(0.016f, V(0, 0), V(55, 0), false).Action);      // it stepped away: chase
        Assert.False(e.InRange);
        Assert.Equal(ClickAction.Walk, e.Step(0.016f, V(0, 0), V(45, 0), false).Action);      // must be inside 40 again to start swinging
        Assert.Equal(ClickAction.Attack, e.Step(0.016f, V(0, 0), V(39, 0), false).Action);
    }

    [Fact]
    public void Executor_AttackClick_GivesUpWhenItCantGetInRange()
    {
        var e = new ClickExecutor { GiveUpAfter = 1f };
        e.Begin(Attack(0), 40f);
        for (int i = 0; i < 4; i++) Assert.Equal(ClickAction.Walk, e.Step(0.2f, V(0, 0), V(300, 0), true).Action);
        Assert.Equal(ClickAction.Walk, e.Step(0.19f, V(0, 0), V(300, 0), true).Action);
        Assert.Equal(ClickAction.GiveUp, e.Step(0.2f, V(0, 0), V(300, 0), true).Action);
    }

    [Fact]
    public void Executor_StallTimerResetsWhenThePathIsBackAgain()
    {
        var e = new ClickExecutor { GiveUpAfter = 1f };
        e.Begin(Use(ClickTargetKind.Npc), 50f);
        e.Step(0.9f, V(0, 0), V(300, 0), true);
        e.Step(0.1f, V(0, 0), V(300, 0), false);                    // a fresh path: the clock restarts
        Assert.Equal(ClickAction.Walk, e.Step(0.9f, V(0, 0), V(300, 0), true).Action);
    }

    [Theory]
    [InlineData(ClickTargetKind.Npc)]
    [InlineData(ClickTargetKind.Chest)]
    [InlineData(ClickTargetKind.Pickup)]
    [InlineData(ClickTargetKind.Door)]
    public void Executor_InteractClick_WalksThenInteractsOnceInRange(ClickTargetKind kind)
    {
        var e = new ClickExecutor();
        e.Begin(Use(kind), 48f);
        Assert.Equal(ClickAction.Walk, e.Step(0.016f, V(0, 0), V(200, 0), false).Action);
        Assert.Equal(ClickAction.Walk, e.Step(0.016f, V(100, 0), V(200, 0), false).Action);
        ClickStep s = e.Step(0.016f, V(155, 0), V(200, 0), false);  // 45 <= 48
        Assert.Equal(ClickAction.Interact, s.Action);
        Assert.Equal(V(200, 0), s.Goal);
        Assert.False(e.Active);                                      // once only
        Assert.Equal(ClickAction.None, e.Step(0.016f, V(155, 0), V(200, 0), false).Action);
    }

    [Fact]
    public void Executor_InteractClick_IsDoneIfTheTargetVanishes()
    {
        var e = new ClickExecutor();
        e.Begin(Use(ClickTargetKind.Pickup), 30f);
        Assert.Equal(ClickAction.Done, e.Step(0.016f, V(0, 0), null, false).Action);
    }

    [Fact]
    public void Executor_RangeIsMeasuredOnTheGroundPlane()
    {
        // 30 px straight down the screen is 60 ground px: out of a 48 px range. 30 px sideways is in.
        var e = new ClickExecutor();
        e.Begin(Use(ClickTargetKind.Npc), 48f);
        Assert.Equal(ClickAction.Walk, e.Step(0.016f, V(0, 0), V(0, 30), false).Action);
        e.Begin(Use(ClickTargetKind.Npc), 48f);
        Assert.Equal(ClickAction.Interact, e.Step(0.016f, V(0, 0), V(30, 0), false).Action);
    }

    [Fact]
    public void Executor_BeginReplacesAndCancelClears()
    {
        var e = new ClickExecutor();
        e.Begin(Attack(1), 30f);
        e.Begin(Ground(10, 10), 0);
        Assert.Equal(ClickKind.Ground, e.Current!.Value.Kind);
        e.Cancel();
        Assert.False(e.Active);
        e.Begin(ClickIntent.None, 0);
        Assert.False(e.Active);
    }
}
