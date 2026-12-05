using System.Globalization;
using System.Text.Json;

namespace Cronk.Core.Sessions;

/// <summary>
/// Where Claude Code and Codex keep their sessions: <c>%CLAUDE_CONFIG_DIR%</c> or <c>%USERPROFILE%\.claude</c>, and
/// <c>%CODEX_HOME%</c> or <c>%USERPROFILE%\.codex</c> (bridge/companion.py, <c>candidates</c> and <c>claude_home</c>).
/// </summary>
public sealed record SessionRoots(string ClaudeHome, string CodexHome)
{
    private static readonly EnumerationOptions Plain = new()
    {
        MatchType = MatchType.Simple, IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = false,
    };

    public static SessionRoots FromEnvironment() => FromEnvironment(Environment.GetEnvironmentVariable);

    /// <summary>The roots from <paramref name="variable"/>; an empty variable counts as unset.</summary>
    public static SessionRoots FromEnvironment(Func<string, string?> variable)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static string? Set(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
        return new SessionRoots(
            Set(variable("CLAUDE_CONFIG_DIR")) ?? Path.Combine(home, ".claude"),
            Set(variable("CODEX_HOME")) ?? Path.Combine(home, ".codex"));
    }

    /// <summary>The default folders under <paramref name="home"/>, ignoring the environment.</summary>
    public static SessionRoots UnderHome(string home) => new(Path.Combine(home, ".claude"), Path.Combine(home, ".codex"));

    /// <summary>Every transcript: Codex <c>sessions\*\*\*\*.jsonl</c>, then Claude <c>projects\*\*.jsonl</c>.</summary>
    public IEnumerable<(string Path, string Source)> Candidates()
    {
        foreach (var path in Glob(Path.Combine(CodexHome, "sessions"), depth: 3, "*.jsonl")) yield return (path, "Codex");
        foreach (var path in Glob(Path.Combine(ClaudeHome, "projects"), depth: 1, "*.jsonl")) yield return (path, "Claude");
    }

    /// <summary>
    /// Session id to pid, from the <c>sessions\&lt;pid&gt;.json</c> files Claude Code keeps while a session runs; null when
    /// that folder is missing (liveness unknown). Unreadable files are skipped.
    /// </summary>
    public IReadOnlyDictionary<string, int>? ClaudeSessionOwners()
    {
        var folder = Path.Combine(ClaudeHome, "sessions");
        if (!Directory.Exists(folder)) return null;
        var owners = new Dictionary<string, int>();
        foreach (var path in Files(folder, "*.json"))
        {
            try
            {
                var info = Py.Parse(File.ReadAllBytes(path));
                if (Py.Get(info, "sessionId") is not { } session || Pid(Py.Get(info, "pid")) is not { } pid) continue;
                owners[Py.Str(session)] = pid;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A session file being written or removed right now: the next poll reads it.
            }
        }
        return owners;
    }

    /// <summary>Python's <c>int(info["pid"])</c>: ints, floats (truncated), numeric text and bools.</summary>
    private static int? Pid(JsonElement? value)
    {
        if (PyNum.From(value) is { } number)
        {
            var whole = Math.Truncate(number.Value);
            return double.IsFinite(whole) && whole is >= int.MinValue and <= int.MaxValue ? (int)whole : null;
        }
        return int.TryParse(Py.AsString(value)?.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var pid) ? pid : null;
    }

    private static IEnumerable<string> Glob(string folder, int depth, string pattern)
    {
        IEnumerable<string> folders = [folder];
        for (var level = 0; level < depth; level++) folders = folders.SelectMany(f => Folders(f));
        return folders.SelectMany(f => Files(f, pattern));
    }

    private static string[] Folders(string folder) => Safely(() => Directory.GetDirectories(folder, "*", Plain));

    private static string[] Files(string folder, string pattern) => Safely(() => Directory.GetFiles(folder, pattern, Plain));

    /// <summary>A missing or unreadable folder has nothing in it, as Python's glob sees it.</summary>
    private static string[] Safely(Func<string[]> list)
    {
        try
        {
            return list();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
