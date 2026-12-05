namespace Cronk.Core.Sign;

/// <summary>The board's front face as four corners: top-left, top-right, bottom-right, bottom-left. Sources/SignProjection.swift:4</summary>
public readonly record struct Quad(PointD Tl, PointD Tr, PointD Br, PointD Bl);

/// <summary>Projects handwriting from face-unit space onto the board's corners as seen on screen. Sources/SignProjection.swift:9</summary>
public static class SignProjection
{
    private const double Degenerate = 1e-9;    // Sources/SignProjection.swift:15-16
    private const double MinOpen = 0.08;       // Sources/SignProjection.swift:35
    private const int RowLength = 8;           // Sources/SignProjection.swift:57

    /// <summary>Maps face units (0,0)=top-left ... (1,1)=bottom-right onto the quad, with perspective.</summary>
    public static Func<PointD, PointD> Homography(Quad q)
    {
        double dx1 = q.Tr.X - q.Br.X, dx2 = q.Bl.X - q.Br.X, dx3 = q.Tl.X - q.Tr.X + q.Br.X - q.Bl.X;
        double dy1 = q.Tr.Y - q.Br.Y, dy2 = q.Bl.Y - q.Br.Y, dy3 = q.Tl.Y - q.Tr.Y + q.Br.Y - q.Bl.Y;
        var det = dx1 * dy2 - dx2 * dy1;
        var g = Math.Abs(det) < Degenerate ? 0 : (dx3 * dy2 - dx2 * dy3) / det;
        var h = Math.Abs(det) < Degenerate ? 0 : (dx1 * dy3 - dx3 * dy1) / det;
        double a = q.Tr.X - q.Tl.X + g * q.Tr.X, b = q.Bl.X - q.Tl.X + h * q.Bl.X, c = q.Tl.X;
        double d = q.Tr.Y - q.Tl.Y + g * q.Tr.Y, e = q.Bl.Y - q.Tl.Y + h * q.Bl.Y, f = q.Tl.Y;
        return p =>
        {
            var w = g * p.X + h * p.Y + 1;
            return new PointD((a * p.X + b * p.Y + c) / w, (d * p.X + e * p.Y + f) / w);
        };
    }

    /// <summary>Signed area in a y-up space: the front face (TL, TR, BR, BL) winds clockwise, so it is negative.</summary>
    public static double Area(Quad q)
    {
        PointD[] p = [q.Tl, q.Tr, q.Br, q.Bl];
        double sum = 0;
        for (var i = 0; i < p.Length; i++)
        {
            PointD from = p[i], to = p[(i + 1) % p.Length];
            sum += from.X * to.Y - to.X * from.Y;
        }
        return sum / 2;
    }

    /// <summary>
    /// True when the written side faces the viewer and is open enough to read (more than 8% of the board's area
    /// when it faces you).
    /// </summary>
    public static bool FaceVisible(Quad q, double reference)
    {
        double a = Area(q), full = Math.Abs(reference);
        return a < 0 && -a > MinOpen * full;
    }

    /// <summary>
    /// The board's width for the marker's strokes: its top edge, thinned with the board when it is tipped toward
    /// or away from you (a board lying flat shows its words squashed, and full-width strokes would pile into a
    /// dark band), never wider than the top edge.
    /// </summary>
    public static double InkWidth(Quad q) =>
        Math.Min(double.Hypot(q.Tr.X - q.Tl.X, q.Tr.Y - q.Tl.Y), Math.Sqrt(Math.Abs(Area(q)) * SignLayout.BoardAspect));

    /// <summary>In a mirrored drawing space the text must still read left to right: swap the sides.</summary>
    public static Quad Readable(Quad q, bool mirrored) => mirrored ? new Quad(q.Tr, q.Tl, q.Bl, q.Br) : q;

    /// <summary>The largest front-facing area in a clip, used as the reference for <see cref="FaceVisible"/>.</summary>
    public static double Reference(IEnumerable<IReadOnlyList<double>> rows, double scale)
    {
        double largest = 0;
        var any = false;
        foreach (var row in rows)
        {
            if (Quad(row, scale) is not { } q) continue;
            var area = Math.Abs(Area(q));
            if (!any || area > largest) largest = area;
            any = true;
        }
        return largest;
    }

    /// <summary>A board row (8 floats, 0...1, y up) in a drawing space of the given size.</summary>
    public static Quad? Quad(IReadOnlyList<double> row, double scale)
    {
        if (row.Count < RowLength) return null;
        PointD P(int i) => new(row[2 * i] * scale, row[2 * i + 1] * scale);
        return new Quad(P(0), P(1), P(2), P(3));
    }
}
