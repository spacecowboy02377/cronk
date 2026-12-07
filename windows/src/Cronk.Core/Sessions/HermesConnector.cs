using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Cronk.Core.Sessions;

/// <summary>
/// Connects Hermes Agent (tools/hermes_hooks.py): Cronk's relay as a shell hook for each followed event in every
/// profile's <c>config.yaml</c>, and its approval in the profile's <c>shell-hooks-allowlist.json</c> (Hermes Desktop and
/// the gateway never ask, so an unapproved hook would be skipped). The default profile is the Hermes folder itself
/// (<c>%LOCALAPPDATA%\hermes</c>); named ones are under its <c>profiles</c>. Only Cronk's own hooks and approvals, from
/// any Cronk.exe, are touched; the hooks block is edited line by line as the Python does, and a profile whose hooks
/// aren't a block map Cronk can read is left as it is.
/// </summary>
public sealed partial class HermesConnector
{
    public const string AllowlistName = "shell-hooks-allowlist.json";
    public const int Timeout = 5;

    /// <summary>The events Cronk follows, in the order connect.py writes them.</summary>
    public static readonly string[] Events =
        ["on_session_start", "pre_llm_call", "post_tool_call", "on_human_input_request", "on_human_input_resolved", "on_session_end"];

    private readonly string command;
    private readonly string home;

    /// <param name="relayExecutable">The Cronk.exe the hooks run, as <c>"&lt;path&gt;" --relay Hermes</c>.</param>
    /// <param name="hermesHome">The Hermes folder; null for <see cref="DefaultHome"/>.</param>
    public HermesConnector(string relayExecutable, string? hermesHome = null)
    {
        if (string.IsNullOrWhiteSpace(relayExecutable) || relayExecutable.Contains('"'))
            throw new ArgumentException("Give the path of Cronk.exe.", nameof(relayExecutable));
        command = $"\"{Path.GetFullPath(relayExecutable)}\" --relay Hermes";
        home = hermesHome ?? DefaultHome;
    }

    /// <summary>HERMES_ROOT, else <c>%LOCALAPPDATA%\hermes</c>.</summary>
    public static string DefaultHome =>
        Environment.GetEnvironmentVariable("HERMES_ROOT") is { Length: > 0 } root ? root
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hermes");

    /// <summary>The hook command every profile gets.</summary>
    public string Command => command;

    /// <summary>Every profile folder with a config.yaml: the default one first, then the named ones by name.</summary>
    public IReadOnlyList<string> Profiles()
    {
        var found = new List<string>();
        if (File.Exists(Path.Combine(home, "config.yaml"))) found.Add(home);
        var named = Path.Combine(home, "profiles");
        if (Directory.Exists(named))
            found.AddRange(Directory.EnumerateDirectories(named)
                .Where(p => File.Exists(Path.Combine(p, "config.yaml")))
                .Order(StringComparer.Ordinal));
        return found;
    }

    /// <summary>The outcome of connecting or disconnecting: files changed, and profiles left alone with why.</summary>
    public sealed record Outcome(IReadOnlyList<string> Profiles, IReadOnlyList<string> Changed, IReadOnlyList<string> Skipped);

    public Outcome Connect() => Apply(remove: false);

    public Outcome Disconnect() => Apply(remove: true);

    /// <summary>Whether any profile carries Cronk's hooks, so the menu can say so.</summary>
    public bool IsConnected() => Profiles().Any(p =>
    {
        try { return File.ReadAllText(Path.Combine(p, "config.yaml")).Split('\n').Any(l => l.Contains("--relay Hermes", StringComparison.Ordinal)); }
        catch (IOException) { return false; }
    });

    private Outcome Apply(bool remove)
    {
        var profiles = Profiles();
        var changed = new List<string>();
        var skipped = new List<string>();
        foreach (var profile in profiles)
        {
            try { changed.AddRange(Configure(profile, remove)); }
            catch (Exception e) when (e is UnreadableException or JsonException or InvalidOperationException)
            {
                skipped.Add($"{Path.Combine(profile, "config.yaml")}: {e.Message}");
            }
        }
        return new Outcome(profiles, changed, skipped);
    }

    /// <summary>Connects (or disconnects) one profile. Returns the files it changed.</summary>
    public IReadOnlyList<string> Configure(string profile, bool remove)
    {
        var changed = new List<string>();
        var config = Path.Combine(profile, "config.yaml");
        var original = File.ReadAllText(config);
        var updated = Edit(original, command, remove);
        var allow = Path.Combine(profile, AllowlistName);
        var current = ReadAllowlist(allow);
        if (updated != original)
        {
            AtomicFile.WriteAllBytes(config, new UTF8Encoding(false).GetBytes(updated));
            changed.Add(config);
        }
        var approvals = current["approvals"]!.AsArray();
        var mine = approvals.Where(a => IsCronk(a?["command"]?.GetValueKind() == JsonValueKind.String ? a["command"]!.GetValue<string>() : null)).ToList();
        var already = mine.Select(a => (a!["event"]?.ToString(), a["command"]?.ToString())).Order().ToList();
        if (remove ? mine.Count == 0 : already.SequenceEqual(Events.Select(e => ((string?)e, (string?)command)).Order())) return changed;
        foreach (var a in mine) approvals.Remove(a);
        if (!remove)
        {
            var now = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'+00:00'", System.Globalization.CultureInfo.InvariantCulture);
            var exe = command[1..command.IndexOf('"', 1)];
            var mtime = File.Exists(exe) ? File.GetLastWriteTimeUtc(exe).ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture) : null;
            foreach (var e in Events)
                approvals.Add(new JsonObject { ["event"] = e, ["command"] = command, ["approved_at"] = now, ["script_mtime_at_approval"] = mtime });
        }
        AtomicFile.WriteAllBytes(allow, JsonSerializer.SerializeToUtf8Bytes(current, new JsonSerializerOptions { WriteIndented = true }));
        changed.Add(allow);
        return changed;
    }

    private static JsonObject ReadAllowlist(string path)
    {
        var raw = File.Exists(path) ? File.ReadAllText(path) : "";
        if (raw.Trim().Length == 0) return new JsonObject { ["approvals"] = new JsonArray() };
        if (JsonNode.Parse(raw, documentOptions: HookFile.Parsing) is not JsonObject list
            || (list["approvals"] is not null && list["approvals"] is not JsonArray))
            throw new UnreadableException($"{path} isn't an allowlist Cronk can read");
        list["approvals"] ??= new JsonArray();
        return list;
    }

    /// <summary>Whether a hook command is a Cronk relay for Hermes, from any copy of the app (Windows or Mac shape).</summary>
    public static bool IsCronk(string? command)
    {
        if (command is null || Words(command.Replace('\\', '/')) is not { } words) return false;
        var windows = words is [var exe, "--relay", "Hermes"] && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        var bare = words is [_, var relay, "Hermes"] && relay.EndsWith("/bridge/relay.py", StringComparison.Ordinal);
        var wrapped = words is [_, "-c", var script, var path] && path.EndsWith("/bridge/relay.py", StringComparison.Ordinal)
                      && script.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, _, "Hermes", ..];
        return windows || bare || wrapped;
    }

    /// <summary>A POSIX shell's words (shlex.split): quotes and backslash escapes; null when a quote is left open.</summary>
    private static List<string>? Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var inWord = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '\'' or '"')
            {
                var close = text.IndexOf(c, i + 1);
                if (close < 0) return null;
                word.Append(text, i + 1, close - i - 1);
                i = close;
                inWord = true;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (inWord) words.Add(word.ToString());
                word.Clear();
                inWord = false;
            }
            else
            {
                word.Append(c);
                inWord = true;
            }
        }
        if (inWord) words.Add(word.ToString());
        return words;
    }

    // ---- the config.yaml edit: tools/hermes_hooks.py, line for line ----

    /// <summary>The profile's hooks aren't laid out as a block map Cronk can edit safely.</summary>
    public sealed class UnreadableException(string message) : Exception(message);

    [GeneratedRegex(@"^hooks:\s*(#.*)?$")] private static partial Regex Key();
    [GeneratedRegex(@"^hooks:\s*(\{\s*\}|null|~)?\s*(#.*)?$")] private static partial Regex EmptyKey();
    [GeneratedRegex(@"^[^:]+:\s*(#.*)?$")] private static partial Regex EventKey();
    [GeneratedRegex(@"\s+#.*$")] private static partial Regex Comment();

    private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;
    private static bool Blank(string line) => line.Trim().Length == 0 || line.TrimStart().StartsWith('#');

    private static string Scalar(string text)
    {
        text = text.Trim();
        if (text.StartsWith('"'))
        {
            try { return JsonSerializer.Deserialize<string>(text[..(text.LastIndexOf('"') + 1)]) ?? text; }
            catch (JsonException) { return text; }
        }
        if (text.StartsWith('\''))
            return text.Count(c => c == '\'') >= 2 ? text[1..text.LastIndexOf('\'')].Replace("''", "'") : text;
        return Comment().Replace(text, "");
    }

    private static string? ItemCommand(IReadOnlyList<string> lines)
    {
        for (var k = 0; k < lines.Count; k++)
        {
            var body = k == 0 ? lines[k].Trim()[2..] : lines[k].Trim();
            if (body.StartsWith("command:", StringComparison.Ordinal)) return Scalar(body["command:".Length..]);
        }
        return null;
    }

    private static (List<string> Before, List<string>? Block, List<string> After) Split(List<string> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (!lines[i].StartsWith("hooks:", StringComparison.Ordinal)) continue;
            if (!EmptyKey().IsMatch(lines[i])) throw new UnreadableException("its hooks aren't a block map");
            var end = i + 1;
            while (end < lines.Count && (Blank(lines[end]) || Indent(lines[end]) > 0)) end++;
            if (end < lines.Count && lines[end].StartsWith('-')) throw new UnreadableException("its hooks are a list, not a map");
            while (end > i + 1 && lines[end - 1].Trim().Length == 0) end--;
            var block = lines[(i + 1)..end];
            if (!Key().IsMatch(lines[i]) && block.Any(b => !Blank(b))) throw new UnreadableException("its hooks aren't a block map");
            return (lines[..i], block, lines[end..]);
        }
        return (lines, null, []);
    }

    private sealed record Event(string Name, int Key, List<(int Start, int End)> Items);

    private static List<Event> EventsIn(List<string> block)
    {
        var keys = Enumerable.Range(0, block.Count).Where(k => !Blank(block[k])).ToList();
        var output = new List<Event>();
        if (keys.Count == 0) return output;
        var width = Indent(block[keys[0]]);
        foreach (var k in keys)
        {
            var line = block[k];
            if (Indent(line) == width && !line.TrimStart().StartsWith("- ", StringComparison.Ordinal))
            {
                var name = line.Trim().Split(':', 2)[0].Trim('\'', '"');
                if (!EventKey().IsMatch(line.Trim())) throw new UnreadableException($"its {name} hooks aren't a block list");
                output.Add(new Event(name, k, []));
            }
            else if (Indent(line) < width || output.Count == 0) throw new UnreadableException("its hooks are indented unevenly");
        }
        for (var n = 0; n < output.Count; n++)
        {
            var (name, k, items) = (output[n].Name, output[n].Key, output[n].Items);
            var end = n + 1 < output.Count ? output[n + 1].Key : block.Count;
            int? dash = null;
            for (var j = k + 1; j < end; j++)
            {
                var line = block[j];
                if (Blank(line)) continue;
                if (line.TrimStart().StartsWith("- ", StringComparison.Ordinal) && (dash is null || Indent(line) == dash))
                {
                    dash = Indent(line);
                    items.Add((j, j + 1));
                }
                else if (items.Count > 0 && dash is { } d && Indent(line) > d) items[^1] = (items[^1].Start, j + 1);
                else throw new UnreadableException($"its {name} hooks aren't a block list");
            }
        }
        return output;
    }

    /// <summary>config.yaml's text with Cronk's hooks taken out, then (unless removing) added for <paramref name="command"/>.</summary>
    public static string Edit(string text, string command, bool remove)
    {
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Split(newline).ToList();
        var (before, found, after) = Split(lines);
        var had = found is not null;
        var block = found ?? [];
        var drop = new HashSet<int>();
        foreach (var e in EventsIn(block))
        {
            var mine = e.Items.Where(i => IsCronk(ItemCommand(block[i.Start..i.End]))).ToList();
            foreach (var (s, end) in mine) for (var j = s; j < end; j++) drop.Add(j);
            if (mine.Count > 0 && mine.Count == e.Items.Count) drop.Add(e.Key);
        }
        block = block.Where((_, j) => !drop.Contains(j)).ToList();
        if (!remove)
        {
            var events = EventsIn(block);
            var keyWidth = events.Count > 0 ? Indent(block[events[0].Key]) : 2;
            var dashes = events.SelectMany(e => e.Items).Select(i => Indent(block[i.Start])).ToList();
            var dash = dashes.Count > 0 ? dashes[0] : keyWidth + 2;
            var quoted = JsonSerializer.Serialize(command, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            foreach (var name in Events)
            {
                string[] entry = [new string(' ', dash) + "- command: " + quoted, new string(' ', dash + 2) + $"timeout: {Timeout}"];
                var existing = EventsIn(block).FirstOrDefault(e => e.Name == name);
                if (existing is not null)
                {
                    var at = existing.Items.Count > 0 ? existing.Items[^1].End : existing.Key + 1;
                    block.InsertRange(at, entry);
                }
                else
                {
                    while (block.Count > 0 && block[^1].Trim().Length == 0) block.RemoveAt(block.Count - 1);
                    block.Add(new string(' ', keyWidth) + name + ":");
                    block.AddRange(entry);
                }
            }
        }
        var hasHooks = block.Any(l => !Blank(l));
        List<string> section = hasHooks ? ["hooks:", .. block] : [];
        if (had) return string.Join(newline, [.. before, .. section, .. after]);
        if (!hasHooks) return text;
        var endsWithNewline = before.Count > 0 && before[^1] == "";
        var body = endsWithNewline ? before[..^1] : before;
        return string.Join(newline, [.. body, .. section, .. (endsWithNewline ? new[] { "" } : [])]);
    }
}
