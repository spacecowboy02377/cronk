using System.Text;

namespace Cronk.Core.Sign;

/// <summary>
/// What Croco writes on his board: a main line in his voice and an optional small line. Sources/SignLayout.swift:5
/// </summary>
/// <param name="SubFallback">
/// What the small line says when <paramref name="Sub"/> has a letter his handwriting can't draw (a Cyrillic or
/// Japanese project name): the session's source, "Claude" or "Codex". Without one, the line is dropped.
/// </param>
public sealed record SignMessage(string Main, string? Sub, ulong Seed, string? SubFallback = null)
{
    private const ulong FnvOffset = 14_695_981_039_346_656_037, FnvPrime = 1_099_511_628_211;

    /// <summary>
    /// A seed for a message's handwriting. The Mac seeds with <c>UInt64(abs(main.hashValue % 1_000_000))</c>
    /// (Sources/Companion.swift:255), but Swift's <c>String.hashValue</c> is randomly seeded per process. This is
    /// FNV-1a 64 over the text's NFC UTF-8 bytes, in the same 0..&lt;1 000 000 range, stable across runs; like
    /// Swift's hash, canonically equivalent spellings get the same seed.
    /// </summary>
    public static ulong SeedFor(string main)
    {
        var hash = FnvOffset;
        foreach (var b in Encoding.UTF8.GetBytes(Characters.Key(main)))
            hash = unchecked((hash ^ b) * FnvPrime);
        return hash % 1_000_000;
    }
}

/// <summary>
/// One pen stroke in face-unit space: x 0...1 across the board, y 0...1 down from its top edge.
/// <paramref name="Width"/> is in the same x units. <paramref name="Part"/> 0 is the main line, 1 the small line,
/// 2 the flourish. Sources/SignLayout.swift:19
/// </summary>
public sealed record SignStroke(IReadOnlyList<PointD> Points, double Width, int Part);

/// <summary>Sources/SignLayout.swift:25</summary>
/// <param name="Caps">Cap height per part, as a fraction of the face height.</param>
public sealed record SignInkPlan(IReadOnlyList<SignStroke> Strokes, IReadOnlyDictionary<int, double> Caps)
{
    public double CapHeight(int part) => Caps.GetValueOrDefault(part);
}

/// <summary>
/// Lays out Croco's handwriting so it fits the board face, with a little wobble per letter. Sources/SignLayout.swift:33
/// </summary>
public static class SignLayout
{
    /// <summary>Private-use character for the doodled berry; write "{berry}" in a message.</summary>
    public const string Berry = "\uE000";                // Sources/SignLayout.swift:35
    public const double MaxWidth = 0.84;                 // Sources/SignLayout.swift:36
    public const double MaxMainCap = 0.40;               // Sources/SignLayout.swift:37, main line cap height, fraction of face height
    public const double SubScale = 0.56;                 // Sources/SignLayout.swift:38

    /// <summary>
    /// The small line is never set smaller than this fraction of the main line: a wide name is middle-truncated
    /// instead (an 18-character "WWW..." once shrank to ~3.8 pt).
    /// </summary>
    public const double SubFloor = 0.5;                  // Sources/SignLayout.swift:41
    public const int SubLimit = 18;                      // Sources/SignLayout.swift:42
    public const double PenWidth = 0.085;                // Sources/SignLayout.swift:43, stroke width per em

    /// <summary>The cardboard's physical width over height (sign_acting BOARD_W / BOARD_H).</summary>
    public const double BoardAspect = 0.80 / 0.40;       // Sources/SignLayout.swift:45

    private const double MinAdvance = 0.01;              // Sources/SignLayout.swift:52
    private const double Gap = 0.10;                     // Sources/SignLayout.swift:55
    private const double MaxBlock = 0.86;                // Sources/SignLayout.swift:57-58
    private const int MinSubLimit = 4;                   // Sources/SignLayout.swift:87
    private const double MissingAdvance = 0.28;          // Sources/SignLayout.swift:105, 113
    private const double Lift = 0.03, Size = 0.04, TurnDegrees = 3;   // Sources/SignLayout.swift:115-117

    public static SignInkPlan Layout(SignMessage m, SignFont font, double aspect)
    {
        var random = new SplitMix64(m.Seed);
        var main = Prepare(m.Main);
        var cap = font.CapHeight;
        // Em size in face-x units: fit the width, and keep the main line short enough to sit with the sub line.
        var mainEm = Math.Min(MaxWidth / Math.Max(Advance(main, font), MinAdvance), MaxMainCap / (cap * aspect));
        var sub = SubLineCharacters(m, font, mainEm);
        var subEm = sub is null ? 0 : Math.Min(mainEm * SubScale, MaxWidth / Math.Max(Advance(sub, font), MinAdvance));
        double Block() => cap * mainEm * aspect + (sub is null ? 0 : Gap + cap * subEm * aspect);
        if (Block() > MaxBlock)
        {
            var shrink = MaxBlock / Block(); mainEm *= shrink; subEm *= shrink;
        }
        var top = (1 - Block()) / 2;
        var mainBase = top + cap * mainEm * aspect;
        var strokes = Line(main, font, mainEm, aspect, mainBase, part: 0, ref random);
        if (sub is not null)
            strokes.AddRange(Line(sub, font, subEm, aspect, mainBase + Gap + cap * subEm * aspect, part: 1, ref random));
        strokes.Add(Flourish(strokes.Where(s => s.Part == 0).ToList(), mainEm, aspect, mainBase, ref random));
        var caps = new Dictionary<int, double> { [0] = cap * mainEm * aspect };
        if (sub is not null) caps[1] = cap * subEm * aspect;
        return new SignInkPlan(strokes, caps);
    }

    /// <summary>
    /// The small line as it will be drawn, or null when there is none: the project name, middle-truncated so it
    /// fits at no less than <see cref="SubFloor"/> of the main line; if it has a letter his handwriting lacks, the
    /// message's fallback (his source's name) instead; if that fails too, nothing. Sources/SignLayout.swift:75
    /// </summary>
    public static string? SubLine(SignMessage m, SignFont font, double aspect)
    {
        var main = Prepare(m.Main);
        var mainEm = Math.Min(MaxWidth / Math.Max(Advance(main, font), MinAdvance), MaxMainCap / (font.CapHeight * aspect));
        return SubLineCharacters(m, font, mainEm) is { } line ? string.Concat(line) : null;
    }

    /// <summary>Sources/SignLayout.swift:81, the private <c>subLine(_:font:mainEm:)</c>.</summary>
    private static string[]? SubLineCharacters(SignMessage m, SignFont font, double mainEm)
    {
        var room = MaxWidth / (mainEm * SubFloor);      // the widest the line may run, in ems of itself
        foreach (var text in new[] { m.Sub, m.SubFallback })
        {
            if (string.IsNullOrEmpty(text)) continue;
            var limit = Math.Min(Characters.Count(text), SubLimit);
            var line = Prepare(Fitted(text, limit));
            while (Advance(line, font) > room && limit > MinSubLimit) { limit -= 1; line = Prepare(Fitted(text, limit)); }
            if (line.All(c => Characters.IsWhitespace(c) || font.Glyph(c) is not null)) return line;
        }
        return null;
    }

    /// <summary>Middle-truncate a project name so its start and end stay recognisable. Sources/SignLayout.swift:94</summary>
    public static string Fitted(string text, int limit)
    {
        var characters = Characters.Of(text);
        if (!(characters.Length > limit && limit > 3)) return text;   // Sources/SignLayout.swift:95
        int keep = limit - 1, head = (keep + 1) / 2, tail = keep - head;
        return string.Concat(characters[..head]) + "…" + string.Concat(characters[^tail..]);
    }

    private static string[] Prepare(string text) => Characters.Of(text.Replace("{berry}", Berry, StringComparison.Ordinal));

    private static double Advance(string[] text, SignFont font)
    {
        double total = 0;
        foreach (var c in text) total += font.Glyph(c)?.Advance ?? MissingAdvance;
        return total;
    }

    private static List<SignStroke> Line(string[] text, SignFont font, double em, double aspect, double baseline,
                                         int part, ref SplitMix64 random)
    {
        var pen = (1 - Advance(text, font) * em) / 2;
        var strokes = new List<SignStroke>();
        foreach (var c in text)
        {
            if (font.Glyph(c) is not { } glyph) { pen += MissingAdvance * em; continue; }
            // His letters wander a little: baseline, size and slant change per letter.
            var lift = random.Signed() * Lift;
            var size = 1 + random.Signed() * Size;
            var turn = random.Signed() * TurnDegrees * Math.PI / 180;
            var centre = new PointD(glyph.Advance / 2, font.XHeight / 2);
            double cos = Math.Cos(turn), sin = Math.Sin(turn);
            foreach (var stroke in glyph.Strokes)
            {
                var mapped = new PointD[stroke.Count];
                for (var i = 0; i < stroke.Count; i++)
                {
                    var p = stroke[i];
                    double dx = (p.X - centre.X) * size, dy = (p.Y - centre.Y) * size;
                    var rx = dx * cos - dy * sin + centre.X;
                    var ry = dx * sin + dy * cos + centre.Y + lift;
                    mapped[i] = new PointD(pen + rx * em, baseline - ry * em * aspect);
                }
                strokes.Add(new SignStroke(mapped, PenWidth * em, part));
            }
            pen += glyph.Advance * em;
        }
        return strokes;
    }

    /// <summary>A quick underline swish under the main line, written last. Sources/SignLayout.swift:134</summary>
    private static SignStroke Flourish(List<SignStroke> main, double em, double aspect, double baseline, ref SplitMix64 random)
    {
        var xs = main.SelectMany(s => s.Points).Select(p => p.X).ToList();
        double left = xs.Count > 0 ? xs.Min() : 0.2, right = xs.Count > 0 ? xs.Max() : 0.8;   // Sources/SignLayout.swift:137
        var y = baseline + 0.16 * em * aspect;                                                // Sources/SignLayout.swift:138
        var bend = random.Signed() * 0.04 * em * aspect;                                      // Sources/SignLayout.swift:139
        var points = new PointD[13];                                                          // Sources/SignLayout.swift:140, 0...12
        for (var i = 0; i <= 12; i++)
        {
            var t = i / 12.0;
            points[i] = new PointD(left - 0.01 + (right - left + 0.03) * t,                   // Sources/SignLayout.swift:142
                                   y + bend * Math.Sin(t * Math.PI) - 0.02 * em * aspect * t);
        }
        return new SignStroke(points, PenWidth * em * 0.9, Part: 2);                         // Sources/SignLayout.swift:144
    }
}

/// <summary>
/// Small deterministic generator, so a message keeps its handwriting while it is shown. Bit for bit the
/// Swift's (and the reference splitmix64.c), so a seed wobbles the same on both platforms. Sources/SignLayout.swift:149
/// </summary>
public struct SplitMix64(ulong seed)
{
    private ulong state = seed;

    public ulong Next()
    {
        unchecked
        {
            state += 0x9E3779B97F4A7C15;                       // Sources/SignLayout.swift:153
            var z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;          // Sources/SignLayout.swift:155
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;          // Sources/SignLayout.swift:156
            return z ^ (z >> 31);
        }
    }

    /// <summary>Uniform in -1...1. Sources/SignLayout.swift:160</summary>
    public double Signed() => (double)(Next() >> 11) / (1UL << 53) * 2 - 1;
}
