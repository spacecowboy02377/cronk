using System.Text.Json;

namespace Cronk.Core.Sessions;

/// <summary>The named pipe hooks send to while Cronk runs: <c>\\.\pipe\cronk-events</c> (the Mac's datagram socket).</summary>
public static class RelayPipe
{
    public const string DefaultName = "cronk-events";

    /// <summary>The largest message the reader takes, as the Mac's <c>recv(4096)</c>.</summary>
    public const int MaxMessage = 4096;
}

/// <summary>
/// What a hook may tell Cronk (bridge/relay.py, <c>forward</c>): only routing fields, the folder's name, and for a
/// Claude session start how it started and a hash of its folder. Prompts and tool input never leave the hook.
/// </summary>
public static class RelayMessage
{
    private static readonly string[] Fields = ["hook_event_name", "session_id", "tool_use_id", "call_id", "notification_type"];
    private static readonly string[] Starts = ["startup", "resume", "clear", "compact"];

    /// <summary>
    /// The message for <paramref name="hookJson"/> from <paramref name="source"/>, or null where relay.py sends nothing.
    /// Only <c>Claude</c>, <c>Codex</c> and <c>Hermes</c> are relayed: the reader ignores any other source. A Hermes
    /// hook is first put in the shape of the Claude hook it stands for (<see cref="HermesHook"/>).
    /// </summary>
    public static byte[]? Build(string source, string hookJson, double now)
    {
        if (source is not ("Claude" or "Codex" or "Hermes")) return null;
        if (Py.Parse(System.Text.Encoding.UTF8.GetBytes(hookJson)) is not { ValueKind: JsonValueKind.Object } data) return null;
        if (source == "Hermes")
        {
            if (HermesHook.Translate(data) is not { } hook) return null;
            data = hook;
        }
        var cwd = Py.Get(data, "cwd");
        if (Py.Truthy(cwd) && Py.AsString(cwd) is null) return null;   // Path(5) raises in relay.py

        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            foreach (var field in Fields)
                if (Py.AsString(Py.Get(data, field)) is { } value) json.WriteString(field, value);
            json.WriteString("source", source);
            json.WriteNumber("ts", now);
            json.WriteString("cwd", SessionText.Name(Py.AsString(cwd) ?? ""));
            if (Py.AsString(Py.Get(data, "hook_event_name")) == "SessionStart" && source is "Claude" or "Hermes")
            {
                var start = Py.AsString(Py.Get(data, "source"));
                json.WriteString("startup", start is not null && Starts.Contains(start) ? start : "");
                if (Py.AsString(cwd) is { } folder && SessionText.IsAbsolute(folder))
                    json.WriteString("folder_id", SessionText.FolderId(folder));
            }
            json.WriteEndObject();
        }
        return buffer.ToArray();
    }
}
