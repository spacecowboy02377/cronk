using Cronk.Core.Art;
using static Cronk.Core.Easing;

namespace Cronk.Core.Stage;

/// <summary>
/// A routine's frame on the perch (Sources/IdleStage.swift:5-18, <c>IdleStage</c>): its clock and its sockets, in
/// the canonical, unmirrored 194-point actor square, y up. The caller mirrors the square when he faces left.
/// </summary>
public readonly record struct IdleStage(string Name, int Sample, RoutineInfo Routine)
{
    /// <summary>The actor square's side in points (Sources/IdleStage.swift:9).</summary>
    public const double Side = 194;

    /// <summary>The source beat the sample shows, rounded half away from zero as Swift's <c>rounded()</c> (Sources/IdleStage.swift:7).</summary>
    public int Frame => (int)Math.Round(Routine.BeatAt(Sample), MidpointRounding.AwayFromZero);

    /// <summary>
    /// Accent pair <paramref name="pair"/> in the actor square (Sources/IdleStage.swift:11-16): on this sample, or on
    /// the sample nearest source <paramref name="beat"/>, shifted by how far he has walked since this sample.
    /// The origin when the routine has no such row or the row is too short.
    /// </summary>
    public PointD Socket(int pair, int? beat = null)
    {
        var i = beat is { } b ? Routine.SampleAt(b) : Sample;
        if (Routine.Accent is not { } rows || i < 0 || i >= rows.Count || rows[i].Length < 2 * pair + 2) return default;
        var relativeTravel = Routine.Offset(i, Side, mirrored: false) - Routine.Offset(Sample, Side, mirrored: false);
        return new PointD(Side * rows[i][2 * pair] + relativeTravel, Side * rows[i][2 * pair + 1]);
    }

    /// <summary>How far through beats <paramref name="lo"/>...<paramref name="hi"/> the sample's beat is, 0...1 (Sources/IdleStage.swift:17).</summary>
    public double Time(int lo, int hi) => Unit((Routine.BeatAt(Sample) - lo) / (hi - lo));

    /// <summary>Eases in over beats a...b and out over c...d (Sources/IdleStage.swift:18).</summary>
    public double Hold(int a, int b, int c, int d) => Smooth(Time(a, b)) * (1 - Smooth(Time(c, d)));
}
