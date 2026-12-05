using Cronk.Core.Motion;

namespace Cronk.Core.Tests.Motion;

/// <summary>Sources/DeskMotion.swift <c>BerryShot</c>: where a berry starts, and its solved arc into his lips.</summary>
public class BerryShotTests
{
    private static readonly PointD Lips = new(500, -400);

    private static double Rise(PointD start, PointD target) =>
        Math.Atan2(start.Y - target.Y, Math.Abs(start.X - target.X)) * 180 / Math.PI;

    [Fact]
    public void TheConstantsAreTheMacs()
    {
        Assert.Equal((120.0, 260.0, -20.0, 60.0), (BerryShot.MinimumToss, BerryShot.Lob, BerryShot.LowestAngle, BerryShot.HighestAngle));
    }

    [Theory]
    [InlineData(0.7)]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void ACursorFarInFrontIsWhereTheBerryStarts(double scale)
    {
        var cursor = new PointD(Lips.X + 400, Lips.Y + 100);
        Assert.Equal(cursor, BerryShot.Start(cursor, Lips, scale, facingLeft: false));
        var left = new PointD(Lips.X - 400, Lips.Y - 50);
        var start = BerryShot.Start(left, Lips, scale, facingLeft: true);
        Assert.Equal(left.X, start.X, 9);
        Assert.Equal(left.Y, start.Y, 9);
    }

    [Theory]
    [InlineData(0.7)]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void ACursorOnHisCheekOrBellyStillGivesAFullTossFromInFront(double scale)
    {
        foreach (var facingLeft in new[] { false, true })
        {
            var ahead = facingLeft ? -1 : 1;
            foreach (var cursor in new[]
                     {
                         Lips,                                                 // right on his lips
                         new PointD(Lips.X - ahead * 3, Lips.Y),               // his cheek, just behind
                         new PointD(Lips.X - ahead * 10, Lips.Y - 70 * scale), // his belly, below and behind
                         new PointD(Lips.X + ahead * 30, Lips.Y + 300),        // high above his head
                     })
            {
                var start = BerryShot.Start(cursor, Lips, scale, facingLeft);
                Assert.True(double.Hypot(start.X - Lips.X, start.Y - Lips.Y) >= BerryShot.MinimumToss * scale - 0.01, $"{cursor} reach");
                Assert.True(facingLeft ? start.X < Lips.X : start.X > Lips.X, $"{cursor} in front");
                Assert.InRange(Rise(start, Lips), BerryShot.LowestAngle - 0.01, BerryShot.HighestAngle + 0.01);
            }
        }
    }

    [Fact]
    public void AStartFromUnderHisFeetIsLiftedIntoTheCone()
    {
        var start = BerryShot.Start(new PointD(Lips.X + 50, Lips.Y - 400), Lips, 1, facingLeft: false);
        Assert.Equal(BerryShot.LowestAngle, Rise(start, Lips), 9);
        var above = BerryShot.Start(new PointD(Lips.X + 10, Lips.Y + 400), Lips, 1, facingLeft: false);
        Assert.Equal(BerryShot.HighestAngle, Rise(above, Lips), 9);
    }

    [Fact]
    public void TheArcStartsAtTheOriginEndsAtTheTargetAndIsLiftedByTheLob()
    {
        var shot = new BerryShot(new PointD(10, 20), new PointD(310, 120), "Berry_Scoop", true, 1.5, 0.8);
        Assert.Equal(shot.Origin, shot.Point(0));
        var end = shot.Point(shot.BiteTime);
        Assert.Equal(310, end.X, 9);
        Assert.Equal(120, end.Y, 9);
        var middle = shot.Point(0.4);
        Assert.Equal(160, middle.X, 9);
        Assert.Equal(70 + 260 * 1.5 * 0.4 * 0.4, middle.Y, 9);
    }
}
