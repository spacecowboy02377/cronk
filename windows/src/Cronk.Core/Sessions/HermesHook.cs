using System.Text.Json;

namespace Cronk.Core.Sessions;

/// <summary>
/// A Hermes Agent shell hook as the Claude Code hook it stands for (bridge/relay.py, <c>hermes</c>). Hermes starts a
/// session at your first message, so its session start greets a new chat the way Claude's startup does. Work by a
/// subagent or a kanban worker never needs you itself, so it isn't followed. The profile's name stands in for the
/// project folder.
/// </summary>
public static class HermesHook
{
    /// <summary>The Hermes events Cronk follows, and the Claude hook each one stands for.</summary>
    public static readonly IReadOnlyDictionary<string, string> Events = new Dictionary<string, string>
    {
        ["on_session_start"] = "SessionStart",
        ["pre_llm_call"] = "UserPromptSubmit",
        ["post_tool_call"] = "PostToolUse",
        ["on_human_input_request"] = "PermissionRequest",
        ["on_human_input_resolved"] = "PostToolUse",
        ["on_session_end"] = "Stop",
    };

    /// <summary>The kinds of human input with which Hermes asks you something, rather than for your OK.</summary>
    private static readonly string[] Questions = ["clarify", "elicitation", "secret"];

    /// <summary>The Claude-shaped hook for a Hermes payload, or null for one Cronk doesn't follow.</summary>
    public static JsonElement? Translate(JsonElement data)
    {
        var extra = Py.Get(data, "extra") is { ValueKind: JsonValueKind.Object } e ? e : (JsonElement?)null;
        var name = Py.AsString(Py.Get(data, "hook_event_name"));
        if (name is null || !Events.TryGetValue(name, out var hook)) return null;
        if (Py.Truthy(Py.Get(data, "parent_session_id")) || Py.Truthy(Py.Get(extra, "parent_session_id"))
            || Py.Truthy(Py.Get(extra, "kanban_task_id"))) return null;

        var profile = Py.AsString(Py.Get(data, "profile")) is { Length: > 0 } p ? p : "default";
        var fields = new Dictionary<string, string?>
        {
            ["hook_event_name"] = hook,
            ["session_id"] = Py.AsString(Py.Get(data, "session_id")),
            ["cwd"] = profile == "default" ? "hermes" : profile,
        };
        var request = Py.AsString(Py.Get(extra, "request_id"));
        switch (name)
        {
            case "on_session_start":
                fields["source"] = "startup";
                break;
            case "on_human_input_request":
                fields["tool_use_id"] = request;
                if (Py.AsString(Py.Get(extra, "kind")) is { } kind && Questions.Contains(kind))
                    (fields["hook_event_name"], fields["notification_type"]) = ("Notification", "elicitation_dialog");
                break;
            case "on_human_input_resolved":
                fields["tool_use_id"] = request;
                break;
            case "on_session_end" when Py.Truthy(Py.Get(extra, "interrupted"))
                                       || Py.Str(Py.Get(extra, "turn_exit_reason")).Contains("interrupt", StringComparison.Ordinal):
                fields["hook_event_name"] = "Interrupt";
                break;
        }
        return JsonSerializer.SerializeToElement(fields);
    }
}
