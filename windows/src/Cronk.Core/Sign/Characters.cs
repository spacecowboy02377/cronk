using System.Buffers;
using System.Globalization;
using System.Text;

namespace Cronk.Core.Sign;

/// <summary>
/// Swift's <c>Character</c>, for the sign: one extended grapheme cluster, held as a string. .NET's text
/// elements follow the same UAX #29 rules, so "🐊" or "e\u0301" count as one letter, as on the Mac.
/// </summary>
internal static class Characters
{
    /// <summary><c>Array(text)</c>: the text's characters in order.</summary>
    public static string[] Of(string text)
    {
        var result = new List<string>(text.Length);
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext()) result.Add(e.GetTextElement());
        return result.ToArray();
    }

    /// <summary><c>text.count</c>.</summary>
    public static int Count(string text) => new StringInfo(text).LengthInTextElements;

    /// <summary><c>Character.isWhitespace</c>: its first scalar has the Unicode White_Space property.</summary>
    public static bool IsWhitespace(string c) =>
        Rune.DecodeFromUtf16(c, out var first, out _) == OperationStatus.Done && Rune.IsWhiteSpace(first);

    /// <summary>
    /// Swift compares characters by canonical equivalence: "é" and "e\u0301" are the same key. NFC gives every
    /// equivalent spelling one key. Text .NET can't normalize (a lone surrogate) is kept as it is.
    /// </summary>
    public static string Key(string c)
    {
        try { return c.IsNormalized() ? c : c.Normalize(); }
        catch (ArgumentException) { return c; }
    }
}
