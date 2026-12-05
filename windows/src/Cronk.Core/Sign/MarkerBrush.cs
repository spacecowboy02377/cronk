namespace Cronk.Core.Sign;

/// <summary>An sRGB colour with straight (unpremultiplied) alpha, components 0...1.</summary>
public readonly record struct SrgbColor(double Red, double Green, double Blue, double Alpha);

/// <summary>A filled circle of ink: where the felt tip lands it lays a little more.</summary>
public readonly record struct InkDot(PointD Center, double Radius);

/// <summary>One straight piece of a stroke, stroked on its own with round caps at its own width.</summary>
public readonly record struct InkSegment(PointD From, PointD To, double Width);

/// <summary>Everything one pen stroke draws: its landing pool, then its segments in order.</summary>
public sealed record InkMark(InkDot Pool, IReadOnlyList<InkSegment> Segments);

/// <summary>
/// Croco's handwriting as felt-tip marker: wobbling width, round ends, a little ink pooling where the pen lands,
/// revealed in stroke order. Sources/MarkerBrush.swift:5
/// <para>
/// The Swift draws with CoreGraphics; here <see cref="Marks"/> returns what to draw, and the renderer draws it:
/// for each mark in order, fill <see cref="InkMark.Pool"/>, then stroke each segment as its own path with round
/// caps and joins, all in <see cref="Ink"/>.
/// </para>
/// </summary>
public static class MarkerBrush
{
    public static readonly SrgbColor Ink = new(0.122, 0.145, 0.2, 0.94);   // Sources/MarkerBrush.swift:6

    private const double MinWidth = 0.6;          // Sources/MarkerBrush.swift:41
    private const double PoolScale = 1.25;        // Sources/MarkerBrush.swift:43
    private const double WobbleDepth = 0.12;      // Sources/MarkerBrush.swift:46
    private const double WobblePerSegment = 0.9;  // Sources/MarkerBrush.swift:46
    private const double WobblePerStroke = 1.7;   // Sources/MarkerBrush.swift:46

    /// <summary>
    /// The strokes (or partial strokes) visible at <c>reveal[part]</c> in 0...1; parts absent from
    /// <paramref name="reveal"/> are fully written. Sources/MarkerBrush.swift:10
    /// </summary>
    public static IReadOnlyList<SignStroke> Revealed(SignInkPlan plan, IReadOnlyDictionary<int, double> reveal)
    {
        var budget = new Dictionary<int, double>();
        foreach (var part in plan.Strokes.Select(s => s.Part).Distinct())
        {
            double total = 0;
            foreach (var stroke in plan.Strokes)
                if (stroke.Part == part) total += Length(stroke.Points);
            budget[part] = total * Math.Min(1, Math.Max(0, reveal.TryGetValue(part, out var r) ? r : 1));
        }
        var result = new List<SignStroke>();
        foreach (var stroke in plan.Strokes)
        {
            var left = budget.GetValueOrDefault(stroke.Part);
            if (!(left > 0)) continue;
            var full = Length(stroke.Points);
            if (full <= left)
            {
                result.Add(stroke);
                budget[stroke.Part] = left - full;
            }
            else
            {
                result.Add(stroke with { Points = Prefix(stroke.Points, left) });
                budget[stroke.Part] = 0;
            }
        }
        return result;
    }

    /// <summary>
    /// What Swift's <c>draw(_:reveal:through:faceWidth:in:)</c> (Sources/MarkerBrush.swift:33) puts on the page, in
    /// drawing order. <paramref name="map"/> takes face units to drawing space; <paramref name="faceWidth"/>
    /// converts stroke widths to points.
    /// </summary>
    public static IReadOnlyList<InkMark> Marks(SignInkPlan plan, IReadOnlyDictionary<int, double> reveal,
                                               Func<PointD, PointD> map, double faceWidth)
    {
        var marks = new List<InkMark>();
        var strokes = Revealed(plan, reveal);
        for (var n = 0; n < strokes.Count; n++)
        {
            var points = strokes[n].Points.Select(map).ToArray();
            if (points.Length == 0) continue;
            var width = Math.Max(MinWidth, strokes[n].Width * faceWidth);
            // A felt tip lays a little more ink where it lands.
            var pool = width * PoolScale / 2;
            var segments = new InkSegment[points.Length - 1];
            for (var i = 0; i < segments.Length; i++)
                segments[i] = new InkSegment(points[i], points[i + 1],
                    width * (1 + WobbleDepth * Math.Sin(i * WobblePerSegment + n * WobblePerStroke)));
            marks.Add(new InkMark(new InkDot(points[0], pool), segments));
        }
        return marks;
    }

    /// <summary>Sources/MarkerBrush.swift:52</summary>
    public static double Length(IReadOnlyList<PointD> points)
    {
        double total = 0;
        for (var i = 0; i + 1 < points.Count; i++)
            total += double.Hypot(points[i + 1].X - points[i].X, points[i + 1].Y - points[i].Y);
        return total;
    }

    /// <summary>Sources/MarkerBrush.swift:56</summary>
    private static PointD[] Prefix(IReadOnlyList<PointD> points, double budget)
    {
        var output = new List<PointD> { points[0] };
        var left = budget;
        for (var i = 0; i + 1 < points.Count; i++)
        {
            PointD a = points[i], b = points[i + 1];
            var d = double.Hypot(b.X - a.X, b.Y - a.Y);
            if (d >= left)
            {
                var t = d > 0 ? left / d : 0;
                output.Add(new PointD(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
                return output.ToArray();
            }
            output.Add(b); left -= d;
        }
        return output.ToArray();
    }
}

/// <summary>
/// What the board shows on the current frame: the laid-out handwriting, how much of each part is written, and the
/// clip's front-facing board area (for edge-on and back-face hiding). Sources/MarkerBrush.swift:73
/// </summary>
public sealed record SignOverlay(SignInkPlan Plan, IReadOnlyDictionary<int, double> Reveal, double Reference)
{
    /// <summary>The 194-point canonical space the board rows are drawn in (Sources/IdleStage.swift:150).</summary>
    public const double BoardSpace = 194;

    /// <summary>
    /// Progress of each part with an ink window at this frame; parts without one are fully written. Swift's static
    /// <c>reveal(ink:frame:)</c>, renamed: C# can't share the name with the <see cref="Reveal"/> property.
    /// Sources/MarkerBrush.swift:79
    /// </summary>
    public static IReadOnlyDictionary<int, double> RevealAt(IEnumerable<IReadOnlyList<int>>? ink, int frame)
    {
        var result = new Dictionary<int, double>();
        foreach (var window in ink ?? [])
        {
            if (window.Count != 3) continue;
            var (start, end, part) = (window[0], window[1], window[2]);
            result[part] = end > start ? Math.Min(1, Math.Max(0, (double)(frame - start) / (end - start))) : (frame >= end ? 1 : 0);
        }
        return result;
    }

    /// <summary>
    /// The pure half of Swift's <c>drawSignInk</c> (Sources/IdleStage.swift:149-155): the marks for one board row
    /// (8 floats, 0...1, y up) in the actor's 194-point space, or null when the board shows its back or is too
    /// edge-on to read. <paramref name="mirrored"/> is whether that space is flipped (he faces the other way):
    /// the corners swap so the words still read left to right.
    /// </summary>
    public IReadOnlyList<InkMark>? InkMarks(IReadOnlyList<double> row, bool mirrored)
    {
        if (SignProjection.Quad(row, BoardSpace) is not { } quad || !SignProjection.FaceVisible(quad, Reference)) return null;
        var face = SignProjection.Readable(quad, mirrored);
        return MarkerBrush.Marks(Plan, Reveal, SignProjection.Homography(face), SignProjection.InkWidth(quad));
    }
}
