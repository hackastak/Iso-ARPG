using System.Numerics;
using Game.Core;
using Game.Core.Combat;
using Xunit;

namespace Game.Core.Tests;

public class HealthStateTests
{
    [Fact]
    public void Damage_ReducesHealth_AndClampsAtZero()
    {
        var h = new HealthState(30);
        Assert.Equal(new DamageResult(true, 10, false), h.ApplyDamage(10));
        Assert.Equal(20, h.Current);
        DamageResult r = h.ApplyDamage(50);
        Assert.True(r.Died);
        Assert.Equal(20, r.Amount); // only what was left
        Assert.Equal(0, h.Current);
        Assert.True(h.IsDead);
    }

    [Fact]
    public void Dead_IgnoresFurtherDamageAndHealing()
    {
        var h = new HealthState(5);
        h.ApplyDamage(5);
        Assert.Equal(DamageResult.Ignored, h.ApplyDamage(1));
        Assert.Equal(0, h.Heal(10));
        Assert.True(h.IsDead);
    }

    [Fact]
    public void InvulnerabilityFrames_BlockHitsUntilTickedAway()
    {
        var h = new HealthState(100);
        h.ApplyDamage(10, invulnerabilityAfterHit: 0.5f);
        Assert.True(h.IsInvulnerable);
        Assert.False(h.ApplyDamage(10).Applied);
        h.Tick(0.3f);
        Assert.False(h.ApplyDamage(10).Applied);
        h.Tick(0.3f);
        Assert.False(h.IsInvulnerable);
        Assert.True(h.ApplyDamage(10).Applied);
        Assert.Equal(80, h.Current);
    }

    [Fact]
    public void ZeroOrNegativeDamage_IsIgnored()
    {
        var h = new HealthState(10);
        Assert.False(h.ApplyDamage(0).Applied);
        Assert.False(h.ApplyDamage(-5).Applied);
        Assert.False(h.ApplyDamage(float.NaN).Applied);
        Assert.Equal(10, h.Current);
    }

    [Fact]
    public void Heal_CapsAtMax_AndResetRestores()
    {
        var h = new HealthState(50);
        h.ApplyDamage(20);
        Assert.Equal(20, h.Heal(100));
        Assert.Equal(50, h.Current);
        h.ApplyDamage(50);
        h.Reset(80);
        Assert.Equal(80, h.Max);
        Assert.Equal(80, h.Current);
        Assert.False(h.IsDead);
    }

    [Fact]
    public void Constructor_RejectsNonPositiveMax()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HealthState(0));
    }
}

public class DamageCalcTests
{
    [Theory]
    [InlineData(10f, 1f, 0f, 10f)]
    [InlineData(10f, 1.5f, 0f, 15f)]
    [InlineData(10f, 1f, 4f, 6f)]
    [InlineData(10f, 1f, 50f, 0f)]
    [InlineData(-5f, 1f, 0f, 0f)]
    [InlineData(10f, 0f, 0f, 0f)]
    [InlineData(10f, 1f, -3f, 10f)] // negative reduction is ignored, not a bonus
    public void Compute(float raw, float mult, float flat, float expected)
        => Assert.Equal(expected, DamageCalc.Compute(raw, mult, flat), 3);

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.2f, 1)]
    [InlineData(7.4f, 7)]
    [InlineData(7.6f, 8)]
    public void DisplayValue(float dmg, int expected) => Assert.Equal(expected, DamageCalc.DisplayValue(dmg));

    [Fact]
    public void Factions()
    {
        Assert.True(CombatRules.CanHit(Faction.Player, Faction.Enemy));
        Assert.True(CombatRules.CanHit(Faction.Enemy, Faction.Player));
        Assert.False(CombatRules.CanHit(Faction.Enemy, Faction.Enemy));
        Assert.False(CombatRules.CanHit(Faction.Player, Faction.Player));
        Assert.True(CombatRules.CanHit(Faction.Neutral, Faction.Enemy));
    }
}

public class CooldownAndTimelineTests
{
    [Fact]
    public void Cooldown_TriggersOnlyWhenReady()
    {
        var c = new Cooldown(0.5f);
        Assert.True(c.Ready);
        Assert.True(c.TryTrigger());
        Assert.False(c.TryTrigger());
        c.Tick(0.4f);
        Assert.False(c.Ready);
        c.Tick(0.2f);
        Assert.True(c.Ready);
        Assert.Equal(0f, c.Remaining);
    }

    [Fact]
    public void Timeline_RunsThroughPhasesInOrder()
    {
        var t = new AttackTimeline(0.1f, 0.1f, 0.1f);
        Assert.False(t.IsRunning);
        t.Start();
        Assert.Equal(AttackPhase.Startup, t.Phase);
        Assert.False(t.JustEnteredActive);

        t.Tick(0.05f);
        Assert.Equal(AttackPhase.Startup, t.Phase);
        t.Tick(0.06f);
        Assert.Equal(AttackPhase.Active, t.Phase);
        Assert.True(t.JustEnteredActive);
        t.Tick(0.01f);
        Assert.False(t.JustEnteredActive); // one tick only
        t.Tick(0.1f);
        Assert.Equal(AttackPhase.Recovery, t.Phase);
        t.Tick(0.1f);
        Assert.Equal(AttackPhase.None, t.Phase);
        Assert.True(t.JustFinished);
        t.Tick(0.1f);
        Assert.False(t.JustFinished);
    }

    [Fact]
    public void Timeline_HugeDeltaStillReportsActiveOnce()
    {
        var t = new AttackTimeline(0.1f, 0.05f, 0.1f);
        t.Start();
        t.Tick(1f); // e.g. a frame hitch: skips past active
        Assert.True(t.JustEnteredActive);
        Assert.True(t.JustFinished);
        Assert.False(t.IsRunning);
    }

    [Fact]
    public void Timeline_ZeroStartupIsActiveImmediately_AndCancelStops()
    {
        var t = new AttackTimeline(0f, 0.1f, 0.1f);
        t.Start();
        Assert.Equal(AttackPhase.Active, t.Phase);
        Assert.True(t.JustEnteredActive);
        t.Cancel();
        Assert.Equal(AttackPhase.None, t.Phase);
        Assert.False(t.IsRunning);
    }

    [Fact]
    public void Timeline_PhaseProgress()
    {
        var t = new AttackTimeline(0.2f, 0.1f, 0.1f);
        t.Start();
        t.Tick(0.1f);
        Assert.Equal(0.5f, t.PhaseProgress, 3);
    }
}

public class KnockbackTraumaHitStopTests
{
    [Fact]
    public void Knockback_HorizontalHitIsFullForce()
    {
        Vector2 v = Knockback.Compute(new Vector2(1, 0), 300, 0);
        Assert.Equal(300, v.X, 3);
        Assert.Equal(0, v.Y, 3);
    }

    [Fact]
    public void Knockback_VerticalHitIsSquashedOnGroundPlane()
    {
        Vector2 v = Knockback.Compute(new Vector2(0, 1), 300, 0);
        Assert.Equal(0, v.X, 3);
        Assert.Equal(150, v.Y, 3);
    }

    [Theory]
    [InlineData(0.5f, 150f)]
    [InlineData(1f, 0f)]
    [InlineData(2f, 0f)]    // clamped
    [InlineData(-1f, 300f)] // clamped
    public void Knockback_Resistance(float resistance, float expectedX)
        => Assert.Equal(expectedX, Knockback.Compute(new Vector2(5, 0), 300, resistance).X, 3);

    [Fact]
    public void Knockback_ZeroDirectionOrForce_IsZero()
    {
        Assert.Equal(Vector2.Zero, Knockback.Compute(Vector2.Zero, 300, 0));
        Assert.Equal(Vector2.Zero, Knockback.Compute(Vector2.UnitX, 0, 0));
    }

    [Fact]
    public void Knockback_DecaysLinearlyToZero()
    {
        var k = new Knockback();
        k.Apply(new Vector2(1, 0), 300, 0);
        k.Tick(0.1f, 1000);
        Assert.Equal(200, k.Velocity.X, 3);
        k.Tick(1f, 1000);
        Assert.Equal(Vector2.Zero, k.Velocity);
        Assert.False(k.IsActive);
    }

    [Fact]
    public void Trauma_ClampsDecaysAndShakeIsSquared()
    {
        var t = new Trauma(decayPerSecond: 1f);
        t.Add(0.5f);
        Assert.Equal(0.25f, t.Shake, 3);
        t.Add(2f);
        Assert.Equal(1f, t.Value);
        t.Tick(0.25f);
        Assert.Equal(0.75f, t.Value, 3);
        t.Tick(5f);
        Assert.Equal(0f, t.Value);
    }

    [Fact]
    public void HitStop_OverlappingRequestsUseLongest_NotSum()
    {
        var h = new HitStopTracker(maxDuration: 0.2f);
        Assert.True(h.Request(0.05f));   // starts a freeze
        Assert.False(h.Request(0.08f));  // extends, doesn't restart
        Assert.Equal(0.08f, h.Remaining, 4);
        Assert.False(h.Request(0.02f));  // shorter request doesn't shorten
        Assert.Equal(0.08f, h.Remaining, 4);
        Assert.False(h.Tick(0.05f));
        Assert.True(h.Tick(0.05f));      // ends exactly once
        Assert.False(h.Active);
        Assert.False(h.Tick(0.05f));
    }

    [Fact]
    public void HitStop_IsCapped()
    {
        var h = new HitStopTracker(maxDuration: 0.1f);
        h.Request(5f);
        Assert.Equal(0.1f, h.Remaining, 4);
        Assert.False(h.Request(0f));
    }
}

public class SteeringTests
{
    [Fact]
    public void GroundDistance_UnsquashesVertical()
    {
        Assert.Equal(64f, Steering.GroundDistance(Vector2.Zero, new Vector2(64, 0)), 3);
        Assert.Equal(64f, Steering.GroundDistance(Vector2.Zero, new Vector2(0, 32)), 3);
    }

    [Fact]
    public void Separation_PushesAwayAndIgnoresFarNeighbours()
    {
        Vector2 push = Steering.Separation(Vector2.Zero, new[] { new Vector2(10, 0), new Vector2(100, 0) }, 20);
        Assert.True(push.X < 0);
        Assert.Equal(0.5f, push.Length(), 3);
        Assert.Equal(Vector2.Zero, Steering.Separation(Vector2.Zero, new[] { new Vector2(30, 0) }, 20));
    }

    [Fact]
    public void Separation_ExactOverlapStillPushes_AndIsClamped()
    {
        Vector2 push = Steering.Separation(Vector2.Zero, new[] { Vector2.Zero, new Vector2(1, 0), new Vector2(-1, 0.5f) }, 20);
        Assert.True(push.Length() <= 1.0001f);
        Assert.NotEqual(Vector2.Zero, Steering.Separation(Vector2.Zero, new[] { Vector2.Zero }, 20));
    }
}

public class EnemyBrainTests
{
    private static readonly EnemyBrainConfig Cfg = new()
    {
        AggroRange = 200, LeashRange = 300, AttackRange = 30, LoseSightTime = 3f,
        AttackStartup = 0.2f, AttackActive = 0.1f, AttackRecovery = 0.2f, AttackCooldown = 1f, HurtStun = 0.2f,
    };

    private static EnemySenses See(float d, bool alive = true, bool los = true) => new(alive, d, los);

    [Fact]
    public void Idle_AggroesOnlyInRangeWithLineOfSight()
    {
        var b = new EnemyBrain(Cfg);
        Assert.Equal(EnemyState.Idle, b.Update(0.016f, See(250)));
        Assert.Equal(EnemyState.Idle, b.Update(0.016f, See(150, los: false)));
        Assert.Equal(EnemyState.Idle, b.Update(0.016f, See(150, alive: false)));
        Assert.Equal(EnemyState.Chase, b.Update(0.016f, See(150)));
        Assert.True(b.StateChanged);
    }

    [Fact]
    public void Chase_KeepsChasingWithoutLineOfSight_UntilLeash()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(150));
        Assert.Equal(EnemyState.Chase, b.Update(0.016f, See(280, los: false)));
        Assert.Equal(EnemyState.Idle, b.Update(0.016f, See(301)));
    }

    [Fact]
    public void Chase_AttacksInRange_ThenRunsFullTimeline_ThenChasesAgain()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(150));
        Assert.Equal(EnemyState.Attack, b.Update(0.016f, See(25)));
        Assert.Equal(AttackPhase.Startup, b.Attack.Phase);
        b.Update(0.25f, See(25));
        Assert.Equal(AttackPhase.Active, b.Attack.Phase);
        Assert.True(b.Attack.JustEnteredActive);
        b.Update(0.1f, See(25));
        Assert.Equal(AttackPhase.Recovery, b.Attack.Phase);
        Assert.Equal(EnemyState.Chase, b.Update(0.2f, See(25)));
        // Cooldown (1 s from attack start) hasn't run out yet: stays in Chase while in range.
        Assert.Equal(EnemyState.Chase, b.Update(0.1f, See(25)));
        b.Update(0.5f, See(25));
        Assert.Equal(EnemyState.Attack, b.Update(0.016f, See(25)));
    }

    [Fact]
    public void Hit_InterruptsAttack_ThenReturnsToChase()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(150));
        b.Update(0.016f, See(25));
        b.NotifyHit();
        Assert.Equal(EnemyState.Hurt, b.State);
        Assert.False(b.Attack.IsRunning);
        Assert.Equal(EnemyState.Hurt, b.Update(0.1f, See(25)));
        Assert.Equal(EnemyState.Chase, b.Update(0.15f, See(25)));
    }

    [Fact]
    public void Hit_FromOutOfSight_StillAggroes()
    {
        var b = new EnemyBrain(Cfg);
        b.NotifyHit();
        b.Update(0.3f, See(250, los: false));
        Assert.Equal(EnemyState.Chase, b.State);
    }

    [Fact]
    public void NoStun_HitDoesNotInterrupt_ButAggroes()
    {
        var b = new EnemyBrain(Cfg with { HurtStun = 0 });
        b.NotifyHit();
        Assert.Equal(EnemyState.Chase, b.State);
        b.Update(0.016f, See(25));
        b.NotifyHit();
        Assert.Equal(EnemyState.Attack, b.State);
        Assert.True(b.Attack.IsRunning);
    }

    [Fact]
    public void Dead_IsFinal()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(150));
        b.NotifyDeath();
        Assert.Equal(EnemyState.Dead, b.State);
        b.NotifyHit();
        Assert.Equal(EnemyState.Dead, b.Update(1f, See(10)));
    }

    [Fact]
    public void TargetDeath_DuringAttack_GoesIdleAfterRecovery()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(150));
        b.Update(0.016f, See(25));
        Assert.Equal(EnemyState.Idle, b.Update(1f, See(25, alive: false)));
    }
}

public class GroundShapesTests
{
    [Fact]
    public void Ellipse_IsSquashedVertically()
    {
        Vector2[] e = GroundShapes.Ellipse(20, 0.5f, 4);
        Assert.Equal(4, e.Length);
        Assert.Equal(20, e[0].X, 3);       // east
        Assert.Equal(10, e[1].Y, 3);       // south, squashed
        Assert.Equal(-20, e[2].X, 3);
    }

    [Fact]
    public void Arc_FacesTheGivenDirection()
    {
        Vector2[] a = GroundShapes.Arc(new Vector2(1, 0), 5, 30, 90, 0.5f, 2);
        Assert.Equal(6, a.Length);
        Assert.Equal(30, a[1].X, 3);  // middle of the outer edge points east
        Assert.Equal(0, a[1].Y, 3);
        Assert.All(a, p => Assert.True(p.X > 0)); // a 90 degree arc facing east stays on the east side
    }
}

public class EnemyBrainPostAggroTests
{
    private static readonly EnemyBrainConfig Cfg = new()
    {
        AggroRange = 200, LeashRange = 300, AttackRange = 30, LoseSightTime = 3f,
        AttackStartup = 0.2f, AttackActive = 0.1f, AttackRecovery = 0.2f, AttackCooldown = 1f, HurtStun = 0.2f,
    };

    private static EnemySenses See(float d, bool los = true) => new(true, d, los);

    [Fact]
    public void InitialAggro_StillRequiresLineOfSight()
    {
        var b = new EnemyBrain(Cfg);
        Assert.Equal(EnemyState.Idle, b.Update(0.016f, See(100, los: false)));
        Assert.Equal(EnemyState.Chase, b.Update(0.016f, See(100)));
    }

    [Fact]
    public void Chase_KeepsHuntingWithoutSight_ThenGivesUpAfterLoseSightTime()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(100));
        Assert.Equal(EnemyState.Chase, b.Update(2.9f, See(100, los: false)));
        Assert.Equal(2.9f, b.TimeSinceSeen, 3);
        Assert.Equal(EnemyState.Idle, b.Update(0.2f, See(100, los: false)));
    }

    [Fact]
    public void Chase_RegainingSightResetsTheCountdown()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(100));
        b.Update(2.5f, See(100, los: false));
        Assert.Equal(EnemyState.Chase, b.Update(0.016f, See(100)));
        Assert.Equal(0f, b.TimeSinceSeen);
        Assert.Equal(EnemyState.Chase, b.Update(2.5f, See(100, los: false)));
    }

    [Fact]
    public void Chase_StillGivesUpPastLeash_EvenWithSight()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(100));
        Assert.Equal(EnemyState.Idle, b.Update(0.016f, See(301)));
    }

    [Fact]
    public void Chase_NeverStartsAnAttackWithoutLineOfSight()
    {
        var b = new EnemyBrain(Cfg);
        b.Update(0.016f, See(100));
        Assert.Equal(EnemyState.Chase, b.Update(0.016f, See(20, los: false)));
        Assert.Equal(EnemyState.Attack, b.Update(0.016f, See(20)));
    }

    [Fact]
    public void ZeroLoseSightTime_GivesUpImmediately()
    {
        var b = new EnemyBrain(Cfg with { LoseSightTime = 0f });
        b.Update(0.016f, See(100));
        Assert.Equal(EnemyState.Idle, b.Update(0.016f, See(100, los: false)));
    }

    [Fact]
    public void HurtFromOutOfSight_ChasesForFullLoseSightTime()
    {
        var b = new EnemyBrain(Cfg);
        b.NotifyHit();
        b.Update(0.3f, See(150, los: false));
        Assert.Equal(EnemyState.Chase, b.State);
        Assert.Equal(EnemyState.Chase, b.Update(2.9f, See(150, los: false)));
        Assert.Equal(EnemyState.Idle, b.Update(0.2f, See(150, los: false)));
    }
}

public class StuckTests
{
    [Fact]
    public void StuckDetector_TriggersOnlyAfterSustainedNoProgress()
    {
        var d = new StuckDetector();
        d.Tick(0.1f, 100, 5);
        Assert.False(d.IsStuck);
        d.Tick(0.2f, 100, 5);
        Assert.True(d.IsStuck);
        d.Tick(0.016f, 100, 90); // moving again
        Assert.False(d.IsStuck);
    }

    [Fact]
    public void StuckDetector_IgnoresMoversThatDontWantToMove()
    {
        var d = new StuckDetector();
        d.Tick(5f, 0, 0);
        d.Tick(5f, 5, 0);
        Assert.False(d.IsStuck);
    }

    [Fact]
    public void WallSlide_RemovesIntoWallComponent_AndPushesAway()
    {
        // Wall on the left, surface normal points right (+X). Trying to go down-left: slide down, nudge right.
        Vector2 v = Steering.WallSlide(new Vector2(-1, 1), new Vector2(1, 0));
        Assert.True(v.Y > 0.5f);
        Assert.True(v.X > 0f);
        Assert.Equal(1f, v.Length(), 3);
    }

    [Fact]
    public void WallSlide_HeadOnPicksTangentBySide()
    {
        Vector2 a = Steering.WallSlide(new Vector2(-1, 0), new Vector2(1, 0), side: 1);
        Vector2 b = Steering.WallSlide(new Vector2(-1, 0), new Vector2(1, 0), side: -1);
        Assert.True(a.Y * b.Y < 0);               // opposite sides
        Assert.True(MathF.Abs(a.Y) > 0.5f);
    }

    [Fact]
    public void WallSlide_MovingAwayIsUnchanged_ZeroStaysZero()
    {
        Vector2 v = Steering.WallSlide(new Vector2(1, 1), new Vector2(1, 0));
        Assert.Equal(Vector2.Normalize(new Vector2(1, 1)).X, v.X, 3);
        Assert.Equal(Vector2.Zero, Steering.WallSlide(Vector2.Zero, new Vector2(1, 0)));
    }
}

