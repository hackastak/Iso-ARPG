using Game.Core.Combat;
using Game.Core.Stats;
using Xunit;

namespace Game.Core.Tests;

public class StatBlockTests
{
    [Fact]
    public void Get_AppliesFlatThenPercent_FromAllSources()
    {
        var s = new StatBlock();
        s.SetBase(StatId.Armor, 10);
        s.SetSource("a", new[] { new StatModifier(StatId.Armor, ModifierKind.Flat, 10) });
        s.SetSource("b", new[]
        {
            new StatModifier(StatId.Armor, ModifierKind.Percent, 0.5f),
            new StatModifier(StatId.Damage, ModifierKind.Flat, 3),
        });
        Assert.Equal(30, s.Get(StatId.Armor), 3); // (10 + 10) * 1.5
        Assert.Equal(3, s.Get(StatId.Damage), 3);
    }

    [Fact]
    public void SetSource_ReplacesPreviousContribution_AndNullRemoves()
    {
        var s = new StatBlock();
        s.SetSource("eq", new[] { new StatModifier(StatId.Damage, ModifierKind.Flat, 4) });
        s.SetSource("eq", new[] { new StatModifier(StatId.Damage, ModifierKind.Flat, 8) });
        Assert.Equal(8, s.Get(StatId.Damage), 3);
        s.SetSource("eq", null);
        Assert.False(s.HasSource("eq"));
        Assert.Equal(0, s.Get(StatId.Damage), 3);
    }

    [Fact]
    public void Changed_FiresOnBaseAndSourceChanges()
    {
        var s = new StatBlock();
        int n = 0;
        s.Changed += () => n++;
        s.SetBase(StatId.MaxHealth, 100);
        s.SetSource("x", new[] { new StatModifier(StatId.MaxHealth, ModifierKind.Flat, 5) });
        Assert.Equal(2, n);
    }

    [Theory]
    [InlineData(StatId.MaxHealth, -50, 1)]
    [InlineData(StatId.Armor, -5, 0)]
    [InlineData(StatId.MoveSpeed, 0, 0.2f)]
    [InlineData(StatId.MoveSpeed, 10, 3)]
    [InlineData(StatId.Damage, -3, -3)]
    public void Clamp_KeepsStatsSane(StatId stat, float value, float expected)
        => Assert.Equal(expected, StatBlock.Clamp(stat, value), 3);

    [Fact]
    public void NonFiniteModifiers_AreIgnored()
    {
        var s = new StatBlock();
        s.SetBase(StatId.Damage, 2);
        s.SetSource("bad", new[] { new StatModifier(StatId.Damage, ModifierKind.Flat, float.NaN) });
        Assert.Equal(2, s.Get(StatId.Damage), 3);
    }

    [Fact]
    public void StatText_DescribesModifiersAndValues()
    {
        Assert.Equal("+4 Damage", StatText.Describe(new StatModifier(StatId.Damage, ModifierKind.Flat, 4)));
        Assert.Equal("-5% Move speed", StatText.Describe(new StatModifier(StatId.MoveSpeed, ModifierKind.Flat, -0.05f)));
        Assert.Equal("+10% Armor", StatText.Describe(new StatModifier(StatId.Armor, ModifierKind.Percent, 0.1f)));
        Assert.Equal("110%", StatText.Value(StatId.MoveSpeed, 1.1f));
        Assert.Equal("120", StatText.Value(StatId.MaxHealth, 120f));
        Assert.Equal("2.5", StatText.Number(2.5f));
    }
}

public class ArmorAndMaxHealthTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(25, 0.8f)]
    [InlineData(100, 0.5f)]
    [InlineData(-10, 1)]
    public void ArmorMultiplier_HasDiminishingReturns(float armor, float expected)
        => Assert.Equal(expected, DamageCalc.ArmorMultiplier(armor), 4);

    [Fact]
    public void SetMax_GainHealsByGain_LossNeverKills()
    {
        var h = new HealthState(100);
        h.ApplyDamage(30);                 // 70/100
        h.SetMax(120);
        Assert.Equal(90, h.Current, 3);    // +20 max = +20 current
        h.SetMax(100);
        Assert.Equal(70, h.Current, 3);
        h.ApplyDamage(65);                 // 5/100
        h.SetMax(50);
        Assert.Equal(1, h.Current, 3);     // would be -45: clamped to 1, not dead
        Assert.False(h.IsDead);
    }

    [Fact]
    public void SetCurrent_ClampsAndClearsInvulnerability()
    {
        var h = new HealthState(100);
        h.ApplyDamage(10, 1f);
        h.SetCurrent(250);
        Assert.Equal(100, h.Current, 3);
        Assert.False(h.IsInvulnerable);
        h.SetCurrent(0);
        Assert.Equal(1, h.Current, 3);
    }
}
