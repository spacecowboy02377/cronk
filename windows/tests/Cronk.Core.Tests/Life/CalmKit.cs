using Cronk.Core.Life;

namespace Cronk.Core.Tests.Life;

/// <summary>
/// The harness of tests/calm/main.swift:9-24: decisions come once a second, and the dice always roll the
/// middle of a range.
/// </summary>
internal static class CalmKit
{
    public static readonly Func<ClosedRange, double> Middle = r => r.LowerBound + (r.UpperBound - r.LowerBound) / 2;

    public static readonly IReadOnlySet<CalmBeat> Starts =
        new HashSet<CalmBeat> { CalmBeat.Fidget, CalmBeat.Moment, CalmBeat.Activity, CalmBeat.Nap };

    /// <summary>
    /// Runs the scheduler from <paramref name="from"/> to <paramref name="to"/>, a decision a second, keeping him
    /// asleep from a nap or away-sleep until it says wake. Returns each second's beat.
    /// </summary>
    public static List<(double T, CalmBeat Beat)> Run(CalmLife calm, double to, double from = 0, bool working = false,
        Func<double, bool>? near = null, Func<double, double>? inputIdle = null, bool asleep = false)
    {
        var beats = new List<(double T, CalmBeat Beat)>();
        for (var i = 0; from + i <= to; i++)
        {
            var t = from + i;
            var beat = calm.Next(t, working, near?.Invoke(t) ?? false, inputIdle?.Invoke(t) ?? 0, asleep);
            if (beat is CalmBeat.Nap or CalmBeat.Sleep) asleep = true;
            if (beat == CalmBeat.Wake) asleep = false;
            beats.Add((t, beat));
        }
        return beats;
    }

    /// <summary>When the first such beat came, or null.</summary>
    public static double? First(IEnumerable<(double T, CalmBeat Beat)> beats, CalmBeat beat, double after = double.NegativeInfinity) =>
        beats.Where(b => b.T > after && b.Beat == beat).Select(b => (double?)b.T).FirstOrDefault();

    public static bool AllBaseline(IEnumerable<(double T, CalmBeat Beat)> beats) => beats.All(b => b.Beat == CalmBeat.Baseline);
}
