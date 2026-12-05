using System.Globalization;
using System.Xml;

namespace Cronk.Core.Sign;

/// <summary>One letter of Croco's handwriting: pen strokes in em units (y up, baseline 0). Sources/SignFont.swift:5</summary>
public sealed record SignGlyph(IReadOnlyList<IReadOnlyList<PointD>> Strokes, double Advance);

/// <summary>The cases of Swift's <c>SignFontError</c> (Sources/SignFont.swift:10).</summary>
public enum SignFontErrorKind { Unreadable, Empty }

/// <summary>Sources/SignFont.swift:10, <c>SignFontError</c>: the file could not be read or parsed, or held no glyphs.</summary>
public sealed class SignFontError : Exception
{
    public SignFontError(SignFontErrorKind kind, string path, Exception? inner = null)
        : base($"{(kind == SignFontErrorKind.Unreadable ? "unreadable" : "empty")}({path})", inner)
    {
        Kind = kind;
        Path = path;
    }

    public SignFontErrorKind Kind { get; }
    public string Path { get; }
}

/// <summary>
/// A single-line (pen-plotter) SVG font. Each glyph is the path the pen takes, so the sign can draw letters
/// stroke by stroke instead of filling outlines. Sources/SignFont.swift:14
/// </summary>
public sealed class SignFont
{
    private readonly Dictionary<string, SignGlyph> glyphs = new(StringComparer.Ordinal);

    /// <summary><paramref name="extras"/> adds Croco's own glyphs (the heart, the berry) on top of the base font.</summary>
    /// <exception cref="SignFontError">Either file is unreadable or has no glyphs.</exception>
    public SignFont(string svg, string extras)
    {
        Load(svg, metrics: true);
        Load(extras, metrics: false);
    }

    public double CapHeight { get; private set; } = 0.68;   // Sources/SignFont.swift:15
    public double XHeight { get; private set; } = 0.545;    // Sources/SignFont.swift:16

    /// <summary>The glyph for one character (a grapheme cluster), or null when his handwriting lacks it.</summary>
    public SignGlyph? Glyph(string c) => glyphs.GetValueOrDefault(Characters.Key(c));

    private void Load(string path, bool metrics)
    {
        var reader = Reader.Parse(path);
        if (reader.Glyphs.Count == 0) throw new SignFontError(SignFontErrorKind.Empty, path);
        var em = reader.UnitsPerEm;
        if (metrics)
        {
            CapHeight = reader.CapHeight / em;
            XHeight = reader.XHeight / em;
        }
        foreach (var (c, glyph) in reader.Glyphs)
        {
            var strokes = SVGPath.Polylines(glyph.Path, tolerance: 4)   // Sources/SignFont.swift:39
                .Select(line => (IReadOnlyList<PointD>)line.Select(p => new PointD(p.X / em, p.Y / em)).ToArray())
                .ToArray();
            glyphs[c] = new SignGlyph(strokes, (glyph.Advance ?? reader.DefaultAdvance) / em);
        }
    }

    /// <summary>Sources/SignFont.swift:44, the XMLParser delegate: reads the font, font-face and glyph elements.</summary>
    private sealed class Reader
    {
        // Sources/SignFont.swift:45
        public double UnitsPerEm = 1000, CapHeight = 680, XHeight = 545, DefaultAdvance = 500;
        public readonly Dictionary<string, (string Path, double? Advance)> Glyphs = new(StringComparer.Ordinal);

        public static Reader Parse(string path)
        {
            var reader = new Reader();
            // The base font names an external DTD: skip it (as XMLParser does) instead of refusing the file.
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, IgnoreComments = true };
            try
            {
                using var file = File.OpenRead(path);
                using var xml = XmlReader.Create(file, settings);
                while (xml.Read())
                    if (xml.NodeType == XmlNodeType.Element) reader.Start(xml.Name, xml.GetAttribute);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException
                                          or ArgumentException or NotSupportedException)
            {
                throw new SignFontError(SignFontErrorKind.Unreadable, path, e);
            }
            return reader;
        }

        private void Start(string name, Func<string, string?> a)
        {
            double? Number(string key) => SwiftNumber.Parse(a(key));
            switch (name)
            {
                case "font":
                    DefaultAdvance = Number("horiz-adv-x") ?? DefaultAdvance;
                    break;
                case "font-face":
                    UnitsPerEm = Number("units-per-em") ?? UnitsPerEm;
                    CapHeight = Number("cap-height") ?? CapHeight;
                    XHeight = Number("x-height") ?? XHeight;
                    break;
                case "glyph":
                    if (a("unicode") is not { } text || Characters.Count(text) != 1) return;
                    Glyphs[Characters.Key(text)] = (a("d") ?? "", Number("horiz-adv-x"));
                    break;
            }
        }
    }
}

/// <summary>Swift's <c>Double(String)</c>: the whole text is one number, no surrounding spaces.</summary>
internal static class SwiftNumber
{
    private const NumberStyles Style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    public static double? Parse(string? text) =>
        text is not null && double.TryParse(text, Style, CultureInfo.InvariantCulture, out var value) ? value : null;
}

/// <summary>Flattens SVG path data into polylines, one per subpath. Sources/SignFont.swift:66</summary>
public static class SVGPath
{
    public static IReadOnlyList<IReadOnlyList<PointD>> Polylines(string d, double tolerance)
    {
        var scanner = new Tokens(d);
        var lines = new List<IReadOnlyList<PointD>>();
        var line = new List<PointD>();
        PointD pen = default, start = default;
        PointD? lastControl = null, lastQuad = null;
        var command = 'M';
        void Flush()
        {
            if (line.Count > 1) lines.Add(line.ToArray());
            line = [];
        }
        while (scanner.Command(current: command) is { } next)
        {
            command = next;
            var relative = char.IsLower(command);
            PointD? Point()
            {
                if (scanner.Number() is not { } x || scanner.Number() is not { } y) return null;
                return relative ? new PointD(pen.X + x, pen.Y + y) : new PointD(x, y);
            }
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                {
                    if (Point() is not { } p) return lines;
                    Flush(); pen = p; start = p; line = [p];
                    command = relative ? 'l' : 'L';   // further pairs are implicit line-tos
                    lastControl = null; lastQuad = null;
                    break;
                }
                case 'L':
                {
                    if (Point() is not { } p) return lines;
                    pen = p; line.Add(p); lastControl = null; lastQuad = null;
                    break;
                }
                case 'H':
                {
                    if (scanner.Number() is not { } x) return lines;
                    pen = new PointD(relative ? pen.X + x : x, pen.Y); line.Add(pen); lastControl = null; lastQuad = null;
                    break;
                }
                case 'V':
                {
                    if (scanner.Number() is not { } y) return lines;
                    pen = new PointD(pen.X, relative ? pen.Y + y : y); line.Add(pen); lastControl = null; lastQuad = null;
                    break;
                }
                case 'C' or 'S':
                {
                    PointD c1;
                    if (char.ToUpperInvariant(command) == 'C') { if (Point() is not { } p) return lines; c1 = p; }
                    else c1 = lastControl is { } last ? new PointD(2 * pen.X - last.X, 2 * pen.Y - last.Y) : pen;
                    if (Point() is not { } c2 || Point() is not { } end) return lines;
                    line.AddRange(Cubic(pen, c1, c2, end, tolerance));
                    pen = end; lastControl = c2; lastQuad = null;
                    break;
                }
                case 'Q' or 'T':
                {
                    PointD c;
                    if (char.ToUpperInvariant(command) == 'Q') { if (Point() is not { } p) return lines; c = p; }
                    else c = lastQuad is { } last ? new PointD(2 * pen.X - last.X, 2 * pen.Y - last.Y) : pen;
                    if (Point() is not { } end) return lines;
                    // Sources/SignFont.swift:107-108
                    var c1 = new PointD(pen.X + 2.0 / 3 * (c.X - pen.X), pen.Y + 2.0 / 3 * (c.Y - pen.Y));
                    var c2 = new PointD(end.X + 2.0 / 3 * (c.X - end.X), end.Y + 2.0 / 3 * (c.Y - end.Y));
                    line.AddRange(Cubic(pen, c1, c2, end, tolerance));
                    pen = end; lastQuad = c; lastControl = null;
                    break;
                }
                case 'Z':
                    if (line.Count > 0) line.Add(start);
                    pen = start; Flush(); line = [pen]; lastControl = null; lastQuad = null;
                    // Deviation: the Swift never consumes numbers after a Z and loops on them forever.
                    // Stop here instead, as it does on any other malformed data.
                    if (!scanner.AtCommandOrEnd()) return lines;
                    break;
                default:
                    return lines;
            }
        }
        Flush();
        return lines;
    }

    private static PointD[] Cubic(PointD p0, PointD p1, PointD p2, PointD p3, double tolerance)
    {
        var hull = double.Hypot(p1.X - p0.X, p1.Y - p0.Y) + double.Hypot(p2.X - p1.X, p2.Y - p1.Y)
                 + double.Hypot(p3.X - p2.X, p3.Y - p2.Y);
        // Sources/SignFont.swift:124
        var steps = Math.Max(2, Math.Min(48, (int)Math.Ceiling(Math.Sqrt(hull / Math.Max(tolerance, 0.01)))));
        var points = new PointD[steps];
        for (var i = 1; i <= steps; i++)
        {
            double t = (double)i / steps, u = 1 - t;
            double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, e = t * t * t;   // Sources/SignFont.swift:127
            points[i - 1] = new PointD(a * p0.X + b * p1.X + c * p2.X + e * p3.X, a * p0.Y + b * p1.Y + c * p2.Y + e * p3.Y);
        }
        return points;
    }

    /// <summary>Sources/SignFont.swift:132. Path data is ASCII, so it is scanned per UTF-16 unit.</summary>
    private sealed class Tokens(string text)
    {
        private int i;

        private void Skip()
        {
            while (i < text.Length && (text[i] == ' ' || text[i] == ',' || IsNewline(text[i]) || text[i] == '\t')) i++;
        }

        /// <summary><c>Character.isNewline</c>.</summary>
        private static bool IsNewline(char c) => c is '\n' or '\r' or '\u000B' or '\u000C' or '\u0085' or '\u2028' or '\u2029';

        private bool IsCommand(char c) => char.IsLetter(c) && c != 'e' && c != 'E';

        /// <summary>The next explicit command letter, or the current one repeated when numbers follow.</summary>
        public char? Command(char current)
        {
            Skip();
            if (i >= text.Length) return null;
            if (IsCommand(text[i])) return text[i++];
            return current;
        }

        /// <summary>True when the next token is a command letter or the end: nothing would be repeated.</summary>
        public bool AtCommandOrEnd()
        {
            Skip();
            return i >= text.Length || IsCommand(text[i]);
        }

        public double? Number()
        {
            Skip();
            var begin = i;
            if (i < text.Length && (text[i] == '-' || text[i] == '+')) i++;
            bool dot = false, digits = false;
            while (i < text.Length)
            {
                var c = text[i];
                if (char.IsNumber(c)) { digits = true; i++; }
                else if (c == '.' && !dot) { dot = true; i++; }
                else if ((c == 'e' || c == 'E') && digits)
                {
                    i++;
                    if (i < text.Length && (text[i] == '-' || text[i] == '+')) i++;
                }
                else break;
            }
            if (!digits || SwiftNumber.Parse(text[begin..i]) is not { } value) { i = begin; return null; }
            return value;
        }
    }
}
