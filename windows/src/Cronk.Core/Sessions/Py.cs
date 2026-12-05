using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Cronk.Core.Sessions;

/// <summary>
/// JSON values seen the way bridge/companion.py sees them, so the port keeps its rules: <c>dict.get</c>, truthiness,
/// <c>str()</c> and <c>a or b</c>. A missing key is <c>null</c>; a JSON null is a <see cref="JsonValueKind.Null"/> element.
/// </summary>
internal static class Py
{
    public static readonly JsonDocumentOptions Parsing = new() { MaxDepth = 1000 };

    /// <summary>
    /// <c>json.loads(bytes)</c>: the value, or null where Python raises. Bytes that aren't UTF-8 are refused up front, as
    /// Python's UnicodeDecodeError did; .NET would accept them and fail later, when a string is read. So is an object
    /// key holding an escaped half of a surrogate pair, which .NET can't compare keys against (Python can).
    /// </summary>
    public static JsonElement? Parse(ReadOnlyMemory<byte> utf8)
    {
        if (!System.Text.Unicode.Utf8.IsValid(utf8.Span)) return null;
        try
        {
            using var document = JsonDocument.Parse(utf8, Parsing);
            var root = document.RootElement;
            if (HasSurrogateEscape(utf8.Span) && !KeysReadable(root)) return null;
            return root.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// A JSON string's text. An escaped half of a surrogate pair, which JavaScript's <c>JSON.stringify</c> writes for a
    /// cut emoji, is kept as that lone char, as Python keeps it; .NET's <c>GetString</c> throws instead.
    /// </summary>
    public static string Text(JsonElement value)
    {
        try
        {
            return value.GetString()!;
        }
        catch (InvalidOperationException) when (value.ValueKind == JsonValueKind.String)
        {
            return Unescape(value.GetRawText());
        }
    }

    /// <summary>A string token's text, quotes included, with every <c>\uXXXX</c> taken as one UTF-16 unit.</summary>
    private static string Unescape(string token)
    {
        var text = new StringBuilder(token.Length);
        for (var i = 1; i < token.Length - 1; i++)
        {
            if (token[i] != '\\')
            {
                text.Append(token[i]);
                continue;
            }
            var escape = token[++i];
            if (escape == 'u')
            {
                text.Append((char)ushort.Parse(token.AsSpan(i + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                i += 4;
                continue;
            }
            text.Append(escape switch { 'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t', _ => escape });
        }
        return text.ToString();
    }

    /// <summary>Whether a <c>\uD800</c>–<c>\uDFFF</c> escape may be in the text (rare: only then are keys checked).</summary>
    private static bool HasSurrogateEscape(ReadOnlySpan<byte> utf8)
    {
        for (var at = utf8.IndexOf("\\u"u8); at >= 0; at = utf8.IndexOf("\\u"u8))
        {
            utf8 = utf8[(at + 2)..];
            if (utf8.Length >= 2 && (utf8[0] | 0x20) == 'd' && (utf8[1] is >= (byte)'8' and <= (byte)'9' || (utf8[1] | 0x20) is >= 'a' and <= 'f'))
                return true;
        }
        return false;
    }

    private static bool KeysReadable(JsonElement value)
    {
        try
        {
            return Readable(value);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        static bool Readable(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Object => value.EnumerateObject().All(p => p.Name is not null && Readable(p.Value)),
            JsonValueKind.Array => value.EnumerateArray().All(Readable),
            _ => true,
        };
    }

    /// <summary><c>obj.get(key)</c>; anything but an object has no keys (where the Python would crash, the port reads nothing).</summary>
    public static JsonElement? Get(JsonElement? obj, string key) =>
        obj is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(key, out var value) ? value : null;

    public static bool Has(JsonElement obj, string key) => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out _);

    /// <summary>Python truthiness: None, False, 0, "", [] and {} are false.</summary>
    public static bool Truthy(JsonElement? value) => value is { } v && v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.String => v.GetRawText().Length > 2,          // more than its quotes
        JsonValueKind.Number => !v.TryGetDouble(out var d) || d != 0,
        JsonValueKind.Array => v.GetArrayLength() > 0,
        JsonValueKind.Object => v.EnumerateObject().Any(),
        _ => false,
    };

    /// <summary><c>a or b</c>.</summary>
    public static JsonElement? Or(JsonElement? a, JsonElement? b) => Truthy(a) ? a : b;

    public static string? AsString(JsonElement? value) => value is { ValueKind: JsonValueKind.String } v ? Text(v) : null;

    public static bool IsObject(JsonElement? value) => value is { ValueKind: JsonValueKind.Object };

    /// <summary>Python's <c>str()</c> of a JSON value (a missing one is <c>None</c>).</summary>
    public static string Str(JsonElement? value)
    {
        if (value is not { } v) return "None";
        return v.ValueKind switch
        {
            JsonValueKind.String => Text(v),
            JsonValueKind.True => "True",
            JsonValueKind.False => "False",
            JsonValueKind.Null or JsonValueKind.Undefined => "None",
            JsonValueKind.Number => NumberText(v),
            _ => v.GetRawText(),
        };
    }

    /// <summary>A call id as the reader uses it: <c>str(call)</c> when truthy, otherwise none.</summary>
    public static string? CallId(JsonElement? value) => Truthy(value) ? Str(value) : null;

    public static bool IsIntegerLiteral(JsonElement number) =>
        number.ValueKind == JsonValueKind.Number && number.GetRawText().IndexOfAny(['.', 'e', 'E']) < 0;

    private static string NumberText(JsonElement number)
    {
        var raw = number.GetRawText();
        if (IsIntegerLiteral(number)) return BigInteger.Parse(raw, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        if (!number.TryGetDouble(out var d)) return raw;
        if (double.IsNaN(d)) return "nan";
        if (double.IsInfinity(d)) return d > 0 ? "inf" : "-inf";
        var text = d.ToString("R", CultureInfo.InvariantCulture).Replace('E', 'e');
        return text.Contains('.') || text.Contains('e') ? text : text + ".0";
    }
}

/// <summary>Which of Python's numbers a JSON number is: <c>type(x) is int</c> excludes floats and bools.</summary>
internal enum NumKind { Int, Float, Bool }

/// <summary>A Python number, enough for the token arithmetic in <c>Companion.handle</c>.</summary>
internal readonly record struct PyNum(NumKind Kind, long Integer, double Real)
{
    public double Value => Kind == NumKind.Float ? Real : Integer;

    public static PyNum Int(long value) => new(NumKind.Int, value, value);
    public static PyNum Float(double value) => new(NumKind.Float, 0, value);

    /// <summary>The number, or null when Python would refuse to do arithmetic with it.</summary>
    public static PyNum? From(JsonElement? value)
    {
        if (value is not { } v) return null;
        switch (v.ValueKind)
        {
            case JsonValueKind.True: return new PyNum(NumKind.Bool, 1, 1);
            case JsonValueKind.False: return new PyNum(NumKind.Bool, 0, 0);
            case JsonValueKind.Number:
                if (Py.IsIntegerLiteral(v) && v.TryGetInt64(out var i)) return Int(i);
                return v.TryGetDouble(out var d) ? Float(d) : null;
            default: return null;
        }
    }

    public static PyNum operator -(PyNum a, PyNum b) =>
        a.Kind != NumKind.Float && b.Kind != NumKind.Float ? Int(a.Integer - b.Integer) : Float(a.Value - b.Value);

    public static bool operator >(PyNum a, PyNum b) =>
        a.Kind != NumKind.Float && b.Kind != NumKind.Float ? a.Integer > b.Integer : a.Value > b.Value;

    public static bool operator <(PyNum a, PyNum b) => b > a;

    /// <summary><c>max(a, b)</c>: the first of equals wins.</summary>
    public static PyNum Max(PyNum a, PyNum b) => b > a ? b : a;

    /// <summary><c>min(a, b)</c>: the first of equals wins.</summary>
    public static PyNum Min(PyNum a, PyNum b) => b < a ? b : a;

    /// <summary>The value when it is a true int (what <c>Ledger.eat</c> accepts).</summary>
    public long? AsInt => Kind == NumKind.Int ? Integer : null;
}
