using System.Numerics;
using Game.Core;
using Xunit;

namespace Game.Core.Tests;

public class IsoMathTests
{
    private static void Near(Vector2 expected, Vector2 actual)
    {
        Assert.InRange(Vector2.Distance(expected, actual), 0f, 1e-4f);
    }

    [Fact]
    public void GridToScreen_And_Back_RoundTrips()
    {
        var g = new Vector2(3.5f, -2f);
        Near(g, IsoMath.ScreenToGrid(IsoMath.GridToScreen(g)));
    }

    [Fact]
    public void GridToScreen_Uses_2to1_Tiles()
    {
        Near(new Vector2(32, 16), IsoMath.GridToScreen(new Vector2(1, 0)));
        Near(new Vector2(-32, 16), IsoMath.GridToScreen(new Vector2(0, 1)));
    }

    [Fact]
    public void ScreenSpace_Up_Is_Straight_Up_With_Half_Vertical_Speed()
        => Near(new Vector2(0, -0.5f), IsoMath.MoveDirection(new Vector2(0, -1), IsoMoveMode.ScreenSpace));

    [Fact]
    public void ScreenSpace_Right_Is_Full_Horizontal_Speed()
        => Near(new Vector2(1, 0), IsoMath.MoveDirection(new Vector2(1, 0), IsoMoveMode.ScreenSpace));

    [Fact]
    public void IsoAxis_Up_Moves_UpRight_On_Screen()
    {
        var d = IsoMath.MoveDirection(new Vector2(0, -1), IsoMoveMode.IsoAxis);
        Assert.True(d.X > 0 && d.Y < 0);
        Assert.Equal(2f, d.X / -d.Y, 3); // 2:1 slope
    }

    [Fact]
    public void IsoAxis_Up_Plus_Right_Is_Horizontal_Right()
    {
        var d = IsoMath.MoveDirection(new Vector2(1, -1), IsoMoveMode.IsoAxis);
        Near(new Vector2(1, 0), d);
    }

    [Fact]
    public void ZeroInput_GivesZero()
    {
        Assert.Equal(Vector2.Zero, IsoMath.MoveDirection(Vector2.Zero, IsoMoveMode.ScreenSpace));
        Assert.Equal(Vector2.Zero, IsoMath.MoveDirection(Vector2.Zero, IsoMoveMode.IsoAxis));
    }

    [Theory]
    [InlineData(1, 0, 0)]    // E
    [InlineData(1, 1, 1)]    // SE
    [InlineData(0, 1, 2)]    // S
    [InlineData(-1, 1, 3)]   // SW
    [InlineData(-1, 0, 4)]   // W
    [InlineData(-1, -1, 5)]  // NW
    [InlineData(0, -1, 6)]   // N
    [InlineData(1, -1, 7)]   // NE
    public void DirectionIndex_Maps_Compass(float x, float y, int expected)
        => Assert.Equal(expected, IsoMath.DirectionIndex(new Vector2(x, y)));

    [Fact]
    public void DirectionIndex_Zero_Returns_Fallback()
        => Assert.Equal(5, IsoMath.DirectionIndex(Vector2.Zero, 5));

    [Fact]
    public void DirectionVector_Inverts_DirectionIndex()
    {
        for (int i = 0; i < 8; i++)
            Assert.Equal(i, IsoMath.DirectionIndex(IsoMath.DirectionVector(i)));
    }

    [Fact]
    public void Facing_From_Squashed_ScreenSpace_Up_Is_North()
    {
        var v = IsoMath.GroundToPerceived(IsoMath.MoveDirection(new Vector2(0, -1), IsoMoveMode.ScreenSpace));
        Assert.Equal(6, IsoMath.DirectionIndex(v));
    }

    [Fact]
    public void Facing_From_IsoAxis_Up_Is_NorthEast()
    {
        var v = IsoMath.GroundToPerceived(IsoMath.MoveDirection(new Vector2(0, -1), IsoMoveMode.IsoAxis));
        Assert.Equal(7, IsoMath.DirectionIndex(v));
    }
}
