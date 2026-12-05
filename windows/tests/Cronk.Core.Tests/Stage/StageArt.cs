using Cronk.Core.Art;
using Cronk.Core.Motion;

namespace Cronk.Core.Tests.Stage;

/// <summary>Routines for the stage checks: the real ones from art/clips.json and hand-made ones.</summary>
internal static class StageArt
{
    private static readonly Lazy<IReadOnlyDictionary<string, ClipInfo>> Clips = new(() => ClipManifest.Load(RepoArt.Folder));

    public static RoutineInfo Routine(string name) =>
        Clips.Value[name].Routine ?? throw new InvalidDataException($"{name} has no routine in art/clips.json");

    /// <summary>The frame the Mac keys marks on: the sample's source beat, rounded half away from zero.</summary>
    public static int Frame(RoutineInfo routine, int sample) => (int)Math.Round(routine.BeatAt(sample), MidpointRounding.AwayFromZero);

    /// <summary>A routine with one sample per beat whose accent row is <paramref name="row"/> on every sample.</summary>
    public static RoutineInfo Flat(int samples, params double[] row) =>
        new("t", "f", false) { Accent = Enumerable.Repeat(row, samples).ToArray() };

    /// <summary>A routine with one sample per beat and the accent row <paramref name="row"/>(sample).</summary>
    public static RoutineInfo Rows(int samples, Func<int, double[]> row) =>
        new("t", "f", false) { Accent = Enumerable.Range(0, samples).Select(row).ToArray() };
}

/// <summary>Near-equality for the stage's geometry.</summary>
internal static class Close
{
    public static void Near(PointD expected, PointD actual, int digits = 9)
    {
        Assert.Equal(expected.X, actual.X, digits);
        Assert.Equal(expected.Y, actual.Y, digits);
    }

    public static void Near(Ink expected, Ink actual)
    {
        Assert.Equal(expected.Rgb, actual.Rgb);
        Assert.Equal(expected.Alpha, actual.Alpha, 9);
    }

    public static void Near(Cubic expected, Cubic actual)
    {
        Near(expected.Start, actual.Start); Near(expected.Control1, actual.Control1);
        Near(expected.Control2, actual.Control2); Near(expected.End, actual.End);
    }

    public static void Near(IReadOnlyList<Cubic> expected, IReadOnlyList<Cubic> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++) Near(expected[i], actual[i]);
    }

    public static void Near(RectD expected, RectD actual)
    {
        Near(expected.Origin, actual.Origin);
        Assert.Equal(expected.Width, actual.Width, 9);
        Assert.Equal(expected.Height, actual.Height, 9);
    }

    /// <summary>A point along a cubic at <paramref name="t"/>.</summary>
    public static PointD At(Cubic c, double t)
    {
        var s = 1 - t;
        return c.Start * (s * s * s) + c.Control1 * (3 * s * s * t) + c.Control2 * (3 * s * t * t) + c.End * (t * t * t);
    }

    /// <summary>The point at <paramref name="degrees"/> counterclockwise (y up) on a circle.</summary>
    public static PointD OnCircle(PointD centre, double radius, double degrees) =>
        new(centre.X + radius * Math.Cos(degrees * Math.PI / 180), centre.Y + radius * Math.Sin(degrees * Math.PI / 180));
}
