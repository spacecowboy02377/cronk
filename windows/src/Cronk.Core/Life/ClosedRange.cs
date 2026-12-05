namespace Cronk.Core.Life;

/// <summary>Swift's <c>ClosedRange&lt;Double&gt;</c>: from <see cref="LowerBound"/> to <see cref="UpperBound"/>, both included.</summary>
public readonly record struct ClosedRange
{
    public ClosedRange(double lowerBound, double upperBound)
    {
        // Swift traps on an inverted range; NaN fails the comparison too.
        if (!(lowerBound <= upperBound))
            throw new ArgumentOutOfRangeException(nameof(upperBound), $"{lowerBound}...{upperBound} is not a range");
        LowerBound = lowerBound;
        UpperBound = upperBound;
    }

    public double LowerBound { get; }
    public double UpperBound { get; }

    /// <summary>Swift's <c>Double.random(in:)</c>: the dice calm life rolls unless a check pins them.</summary>
    public static double RandomIn(ClosedRange range) =>
        range.LowerBound + Random.Shared.NextDouble() * (range.UpperBound - range.LowerBound);
}
