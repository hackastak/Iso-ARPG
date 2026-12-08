using Game.Core.Audio;
using Game.Core.Combat;
using Xunit;

namespace Game.Core.Tests;

/// <summary>When the combat music is on (GD-19): aggro, the enter delay, the hold time and area changes.</summary>
public class CombatMusicTests
{
    [Theory]
    [InlineData(EnemyState.Idle, false)]
    [InlineData(EnemyState.Chase, true)]
    [InlineData(EnemyState.Attack, true)]
    [InlineData(EnemyState.Hurt, true)]
    [InlineData(EnemyState.Dead, false)]
    public void WhichEnemyStatesCountAsAggroed(EnemyState state, bool aggroed)
        => Assert.Equal(aggroed, CombatMusicState.IsAggroed(state));

    [Fact]
    public void StartsAfterTheEnterDelayOfContinuousAggro()
    {
        var c = new CombatMusicState { EnterDelay = 0.3f, HoldSeconds = 5f };
        Assert.Equal(CombatChange.None, c.Tick(0.2f, 1));
        Assert.False(c.InCombat);
        Assert.Equal(CombatChange.Entered, c.Tick(0.2f, 1));
        Assert.True(c.InCombat);
        Assert.Equal(CombatChange.None, c.Tick(0.2f, 2));         // already in combat
    }

    [Fact]
    public void ABlipOfAggroDoesNotStartCombat()
    {
        var c = new CombatMusicState { EnterDelay = 0.3f };
        c.Tick(0.2f, 1);
        c.Tick(0.2f, 0);                                          // lost it: the timer starts over
        c.Tick(0.2f, 1);
        Assert.False(c.InCombat);
    }

    [Fact]
    public void ZeroEnterDelayStartsAtOnce()
    {
        var c = new CombatMusicState { EnterDelay = 0f };
        Assert.Equal(CombatChange.Entered, c.Tick(0.016f, 1));
    }

    [Fact]
    public void EndsAfterTheHoldTimeWithNoAggro()
    {
        var c = new CombatMusicState { EnterDelay = 0f, HoldSeconds = 5f };
        c.Tick(0.1f, 1);
        Assert.Equal(CombatChange.None, c.Tick(4.9f, 0));
        Assert.True(c.InCombat);
        Assert.Equal(CombatChange.Exited, c.Tick(0.2f, 0));
        Assert.False(c.InCombat);
        Assert.Equal(CombatChange.None, c.Tick(10f, 0));          // nothing more to report
    }

    [Fact]
    public void AggroDuringTheHoldRestartsTheHoldTime()
    {
        var c = new CombatMusicState { EnterDelay = 0f, HoldSeconds = 5f };
        c.Tick(0.1f, 1);
        c.Tick(4f, 0);
        c.Tick(0.1f, 1);                                          // another enemy noticed us
        Assert.Equal(CombatChange.None, c.Tick(4f, 0));
        Assert.True(c.InCombat);
        Assert.Equal(CombatChange.Exited, c.Tick(1.1f, 0));
    }

    [Fact]
    public void ManySmallTicksBehaveLikeOneBigOne()
    {
        var c = new CombatMusicState { EnterDelay = 0f, HoldSeconds = 4f };
        c.Tick(0.2f, 1);
        int exits = 0;
        for (int i = 0; i < 100; i++)
            if (c.Tick(0.05f, 0) == CombatChange.Exited) { exits++; Assert.InRange(i, 78, 80); }
        Assert.Equal(1, exits);
    }

    [Fact]
    public void AreaChange_EndsCombatAtOnceWhenTheEnemiesAreGone()
    {
        var c = new CombatMusicState { EnterDelay = 0f, HoldSeconds = 5f };
        c.Tick(0.1f, 3);
        Assert.Equal(CombatChange.Exited, c.AreaChanged(0));
        Assert.False(c.InCombat);
        Assert.Equal(CombatChange.None, c.AreaChanged(0));
    }

    [Fact]
    public void AreaChange_KeepsCombatWhenEnemiesFollow()
    {
        var c = new CombatMusicState { EnterDelay = 0f, HoldSeconds = 5f };
        c.Tick(0.1f, 3);
        Assert.Equal(CombatChange.None, c.AreaChanged(2));        // walked across a seamless join with a chase on
        Assert.True(c.InCombat);
    }

    [Fact]
    public void Reset_ClearsEverything()
    {
        var c = new CombatMusicState { EnterDelay = 0f };
        c.Tick(0.1f, 1);
        c.Reset();
        Assert.False(c.InCombat);
        Assert.Equal(CombatChange.Entered, c.Tick(0.1f, 1));
    }
}
