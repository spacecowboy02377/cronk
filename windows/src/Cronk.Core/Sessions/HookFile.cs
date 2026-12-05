using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Cronk.Core.Sessions;

/// <summary>
/// One project hook file: <c>.claude\settings.local.json</c> or <c>.codex\hooks.json</c>, and the edits of
/// tools/connect.py on it. Cronk's group is <c>{"hooks": [{"type": "command", "command": …, "timeout": 2}]}</c>; any
/// group of exactly that shape whose command runs an .exe with <c>--relay &lt;source&gt;</c> is Cronk's, wherever that
/// Cronk.exe lives.
/// </summary>
internal sealed partial class HookFile(string path, string source)
{
    private const int Timeout = 2;
    private static readonly string[] CodexEvents = ["PermissionRequest", "PostToolUse", "Stop"];
    private static readonly string[] ClaudeEvents = [.. CodexEvents, "PostToolUseFailure", "SessionStart", "UserPromptSubmit"];

    /// <summary>Python's json.load nests freely and keeps the last of repeated keys; Cronk refuses those files instead.</summary>
    public static readonly JsonDocumentOptions Parsing = new() { MaxDepth = 1000, AllowDuplicateProperties = false };

    private static readonly JsonWriterOptions Format = new()
    {
        Indented = true, IndentSize = 2, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Path { get; } = path;
    public string Source { get; } = source;
    public string Folder => System.IO.Path.GetDirectoryName(Path)!;

    private string[] Events => Source == "Claude" ? ClaudeEvents : CodexEvents;

    /// <summary>The file with Cronk's group in each of its events (older Cronk groups replaced), or null when it already is.</summary>
    /// <exception cref="InvalidDataException">The file isn't a JSON object with an object of hooks.</exception>
    public JsonObject? Connected(string command)
    {
        var config = Load(strict: true) ?? [];
        var before = config.ToJsonString();
        if (config["hooks"] is null && !config.ContainsKey("hooks")) config["hooks"] = new JsonObject();
        if (config["hooks"] is not JsonObject hooks) throw Broken("its \"hooks\" isn't an object");
        var group = Group(command);
        foreach (var name in Events)
        {
            if (hooks[name] is not JsonArray entries)
            {
                if (hooks.ContainsKey(name)) throw Broken($"its \"{name}\" hooks aren't a list");
                hooks[name] = entries = [];
            }
            foreach (var stale in entries.Where(e => IsCronk(e) && !Same(e, group)).ToArray()) entries.Remove(stale);
            if (!entries.Any(e => Same(e, group))) entries.Add(group.DeepClone());
        }
        return config.ToJsonString() == before ? null : config;
    }

    /// <summary>The file without any Cronk group, or null when it has none (or can't be read: then nothing of Cronk's is in it).</summary>
    public JsonObject? Disconnected()
    {
        if (Load(strict: false) is not { } config || config["hooks"] is not JsonObject hooks) return null;
        var removed = false;
        foreach (var (name, value) in hooks.ToArray())
        {
            if (value is not JsonArray entries) continue;
            var ours = entries.Where(IsCronk).ToArray();
            if (ours.Length == 0) continue;
            foreach (var group in ours) entries.Remove(group);
            if (entries.Count == 0) hooks.Remove(name);
            removed = true;
        }
        if (!removed) return null;
        if (hooks.Count == 0) config.Remove("hooks");
        return config;
    }

    public bool HasCronk() =>
        Load(strict: false)?["hooks"] is JsonObject hooks
        && hooks.Any(e => e.Value is JsonArray entries && entries.Any(IsCronk));

    /// <summary>Writes atomically, indented by two spaces with a final newline, as connect.py's json.dump did.</summary>
    public void Write(JsonObject config)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Format)) config.WriteTo(writer);
        buffer.WriteByte((byte)'\n');
        AtomicFile.WriteAllBytes(Path, buffer.ToArray());
    }

    private JsonObject? Load(bool strict)
    {
        if (!File.Exists(Path)) return null;
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(File.ReadAllText(Path), documentOptions: Parsing);
            // Read every key and string now, not midway through an edit: an escaped half of a surrogate pair (a cut
            // emoji) can't be written back, so Cronk leaves such a file alone.
            _ = node?.ToJsonString();
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            var why = e is InvalidOperationException ? "it holds text that can't be written back" : "it isn't valid JSON";
            return strict ? throw Broken(why, e) : null;
        }
        if (node is JsonObject config) return config;
        return strict ? throw Broken("it isn't a JSON object") : null;
    }

    private InvalidDataException Broken(string why, Exception? inner = null) =>
        new($"Cronk won't change {Path}: {why}.", inner);

    private static JsonObject Group(string command) => new()
    {
        ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = command, ["timeout"] = Timeout }),
    };

    private bool IsCronk(JsonNode? entry) =>
        entry is JsonObject { Count: 1 } group && group["hooks"] is JsonArray { Count: 1 } list
        && list[0] is JsonObject { Count: 3 } hook
        && Text(hook["type"]) == "command" && Number(hook["timeout"]) == Timeout
        && Text(hook["command"]) is { } command && RelayCommand().Match(command) is { Success: true } match
        && match.Groups["source"].Value == Source;

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    private static double? Number(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number
            ? double.Parse(value.ToJsonString(), CultureInfo.InvariantCulture)
            : null;

    /// <summary>Python's == on JSON: objects regardless of key order, numbers by value.</summary>
    private static bool Same(JsonNode? a, JsonNode? b) => (a, b) switch
    {
        (null, null) => true,
        (JsonObject x, JsonObject y) => x.Count == y.Count && x.All(p => y.TryGetPropertyValue(p.Key, out var v) && Same(p.Value, v)),
        (JsonArray x, JsonArray y) => x.Count == y.Count && x.Zip(y).All(pair => Same(pair.First, pair.Second)),
        (JsonValue x, JsonValue y) when x.GetValueKind() == JsonValueKind.Number && y.GetValueKind() == JsonValueKind.Number =>
            Number(x) == Number(y),
        (JsonValue x, JsonValue y) => x.GetValueKind() == y.GetValueKind() && x.ToJsonString() == y.ToJsonString(),
        _ => false,
    };

    [GeneratedRegex("""^"[^"]+\.[eE][xX][eE]" --relay (?<source>Claude|Codex)\z""")]
    private static partial Regex RelayCommand();
}
