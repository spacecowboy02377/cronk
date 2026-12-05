using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cronk.Core.Sessions;

/// <summary>
/// <c>stamp()</c>, <c>label()</c> and the folder rules of bridge/companion.py and bridge/relay.py. Paths follow Python's
/// <c>ntpath</c> (the reader runs on Windows), with a rooted path such as <c>/code/pond</c> counting as absolute.
/// </summary>
public static partial class SessionText
{
    /// <summary>Labels keep at most this many characters.</summary>
    public const int LabelLength = 48;

    /// <summary>Seconds since 1970 from a record's time: seconds, milliseconds (above 1e11) or an ISO 8601 text.</summary>
    public static double Stamp(JsonElement? value)
    {
        if (PyNum.From(value) is { } number) return number.Value > 1e11 ? number.Value / 1000 : number.Value;
        if (Py.AsString(value) is not { } text) return 0;
        text = text.Replace("Z", "+00:00", StringComparison.Ordinal);
        if (!IsoTime().IsMatch(text)) return 0;
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var time)
            ? (time.UtcDateTime - DateTime.UnixEpoch).TotalSeconds
            : 0;
    }

    /// <summary>The printable characters of a folder's name, at most 48: all the UI ever learns of a project.</summary>
    public static string Label(string? path)
    {
        var name = new StringBuilder();
        var kept = 0;
        for (var rest = Name(path ?? "").AsSpan(); !rest.IsEmpty;)
        {
            // A lone surrogate (from a cut emoji) decodes as invalid: Python's isprintable() is false for it.
            var status = Rune.DecodeFromUtf16(rest, out var rune, out var used);
            rest = rest[used..];
            if (status != System.Buffers.OperationStatus.Done || !IsPrintable(rune)) continue;
            if (kept++ == LabelLength) break;
            name.Append(rune.ToString());
        }
        return name.ToString();
    }

    /// <summary><c>label()</c> of any JSON value: <c>Path(str(path or "")).name</c>.</summary>
    internal static string Label(JsonElement? value) => Label(Py.Truthy(value) ? Py.Str(value) : "");

    /// <summary><c>Path(path).name</c>: the last part, ignoring trailing separators, <c>.</c> parts and the drive.</summary>
    public static string Name(string path)
    {
        var (_, _, rest) = SplitRoot(path.Replace('/', '\\'));
        var parts = rest.Split('\\', StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".").ToArray();
        return parts.Length == 0 ? "" : parts[^1];
    }

    /// <summary><c>os.path.isabs</c> as Python 3.12 has it on Windows.</summary>
    public static bool IsAbsolute(string path)
    {
        var start = path.Length > 3 ? path[..3] : path;
        start = start.Replace('/', '\\');
        return start.StartsWith('\\') || (start.Length >= 3 && start[1] == ':' && start[2] == '\\');
    }

    /// <summary><c>ntpath.normpath</c>: one separator, no <c>.</c> parts, <c>..</c> resolved where it can be.</summary>
    public static string NormPath(string path)
    {
        var (drive, root, rest) = SplitRoot(path.Replace('/', '\\'));
        var parts = new List<string>(rest.Split('\\'));
        var i = 0;
        while (i < parts.Count)
        {
            if (parts[i].Length == 0 || parts[i] == ".") parts.RemoveAt(i);
            else if (parts[i] == "..")
            {
                if (i > 0 && parts[i - 1] != "..") { parts.RemoveRange(i - 1, 2); i--; }
                else if (i == 0 && root.Length > 0) parts.RemoveAt(i);
                else i++;
            }
            else i++;
        }
        var prefix = drive + root;
        if (prefix.Length == 0 && parts.Count == 0) parts.Add(".");
        return prefix + string.Join('\\', parts);
    }

    /// <summary>The hashed folder the ledger and the relay agree on: SHA-256 of the normalised path, lowercase hex.</summary>
    public static string FolderId(string folder) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(NormPath(folder))));

    /// <summary><c>ntpath.splitroot</c> for a path already using backslashes: (drive, root, rest).</summary>
    private static (string Drive, string Root, string Tail) SplitRoot(string p)
    {
        if (p.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var server = p.IndexOf('\\', 2);
            if (server < 0) return (p, "", "");
            var share = p.IndexOf('\\', server + 1);
            if (share < 0) return (p, "", "");
            return (p[..share], "\\", p[(share + 1)..]);
        }
        if (p.Length >= 2 && p[1] == ':')
        {
            var hasRoot = p.Length > 2 && p[2] == '\\';
            return (p[..2], hasRoot ? "\\" : "", p[(hasRoot ? 3 : 2)..]);
        }
        return p.StartsWith('\\') ? ("", "\\", p[1..]) : ("", "", p);
    }

    /// <summary><c>str.isprintable</c>: not Other or Separator, except the ASCII space.</summary>
    private static bool IsPrintable(Rune rune) => rune.Value == ' ' || Rune.GetUnicodeCategory(rune) switch
    {
        UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse
            or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.SpaceSeparator => false,
        _ => true,
    };

    /// <summary>What <c>datetime.fromisoformat</c> accepts, after <c>Z</c> became <c>+00:00</c>.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}([T ]\d{2}(:\d{2}(:\d{2}([.,]\d+)?)?)?([+-]\d{2}(:?\d{2}(:?\d{2}([.]\d+)?)?)?)?)?$")]
    private static partial Regex IsoTime();
}
