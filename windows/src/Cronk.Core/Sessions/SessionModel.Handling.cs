using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cronk.Core.Sessions;

public sealed partial class SessionModel
{
    /// <summary>
    /// <c>Companion.handle</c> for one record, with its nested helpers (notice, encounter, reply, wait, clear,
    /// user_message, tool, eat) as methods. Python's dynamic reads are kept through <see cref="Py"/>; where the Python
    /// would crash on a malformed record, the port reads the value as missing instead.
    /// </summary>
    private sealed partial class Handling
    {
        private static readonly string[] Envelopes =
            ["<environment_context>", "<subagent_notification>", "<agent_message", "<collaboration_mode>"];
        private const string QuestionReply = "<send_user_message_question_reply>";

        private readonly SessionModel m;
        private readonly string source, session;
        private readonly SessionKey key;
        private readonly JsonElement obj;
        private readonly JsonElement? payload, folder;
        private readonly string? record;
        private readonly bool recordTruthy;
        private readonly double at;
        private readonly bool live;

        public Handling(SessionModel model, string source, string session, JsonElement obj, double at, bool live)
        {
            (m, this.source, this.session, this.obj, this.at, this.live) = (model, source, session, obj, at, live);
            key = new SessionKey(source, session);
            payload = Py.Get(obj, "payload");
            var type = Py.Get(obj, "type");
            record = type is null ? "" : Py.AsString(type);
            recordTruthy = Py.Truthy(type);
            folder = Py.Or(Py.Get(obj, "cwd"), Py.Get(payload, "cwd"));
        }

        private bool InBackground => m.Background.Contains(key);

        public void Run()
        {
            var project = SessionText.Label(folder);
            if (project.Length > 0) m.Names[key] = project;
            var origin = Py.Get(payload, "source");
            if (record == "session_meta" && Py.IsObject(origin) && Py.Has(origin!.Value, "subagent")) m.Background.Add(key);

            var hook = Py.Or(Py.Get(obj, "hook_event_name"), Py.Get(obj, "hookEvent"));
            if (Py.Truthy(hook) || (Py.Has(obj, "ts") && recordTruthy))
                OnHook(Py.Truthy(hook) ? Py.AsString(hook) : record);
            else if (source == "Codex")
                OnCodex();
            else
                OnClaude();
        }

        // ---- the three kinds of record ----

        private void OnHook(string? hookEvent)
        {
            var call = Py.CallId(Py.Or(Py.Get(obj, "tool_use_id"), Py.Get(obj, "call_id")));
            var notification = Py.AsString(Py.Get(obj, "notification_type"));
            switch (hookEvent)
            {
                case "SessionStart":
                    Encounter(Py.AsString(Py.Get(obj, "startup")) == "startup" || Py.AsString(Py.Get(obj, "trigger")) == "startup");
                    break;
                case "PermissionRequest":
                    Wait("approval", call);
                    break;
                case "Notification" when notification is "permission_prompt" or "elicitation_dialog":
                    Wait(notification == "permission_prompt" ? "approval" : "question", call);
                    break;
                case "PostToolUse" or "PostToolUseFailure":
                    Clear(call, fallback: true);
                    var tool = Py.Str(Py.Or(Py.Get(obj, "tool_name"), Py.Get(obj, "toolName"))).ToLowerInvariant();
                    Notice("work", action: Tools.GetValueOrDefault(tool, ""));
                    break;
                case "UserPromptSubmit":
                    Reply();
                    ClearAll();
                    Notice("work", action: "start");
                    break;
                case "SessionEnd" or "Stop" or "Interrupt":
                    m.active.Remove(key);
                    ClearAll(keepAsync: hookEvent == "Stop");
                    if (hookEvent == "Stop") Notice("done");
                    break;
            }
        }

        private void OnCodex()
        {
            var typ = Py.Get(payload, "type") is { } t ? Py.AsString(t) : "";
            var callRaw = Py.Or(Py.Get(payload, "call_id"), Py.Get(payload, "id"));
            var call = Py.CallId(callRaw);
            if (record == "session_meta") Encounter(true);
            else if (record == "token_usage_record")
            {
                m.modern.Add(key);
                Eat(Py.Get(payload, "response_id"), IntOrZero(Py.Get(Py.Get(payload, "usage"), "output_tokens")));
            }
            else if (record == "event_msg" && typ == "token_count") LegacyTokens();
            else if (record == "response_item") OnCodexItem(typ, callRaw, call);
            else if (record == "event_msg") OnCodexEvent(typ, call);
        }

        private void OnCodexItem(string? typ, JsonElement? callRaw, string? call)
        {
            if (typ == "message" && Py.AsString(Py.Get(payload, "role")) == "user")
            {
                var metadata = Py.Get(payload, "internal_chat_message_metadata_passthrough");
                UserMessage(Py.Get(payload, "content"), Py.Get(metadata, "content_item_kinds"));
            }
            else if (typ is "function_call" or "custom_tool_call")
            {
                Tool(Py.Get(payload, "name"), call);
                // Async dialogs remain outstanding after their immediate tool acknowledgement.
                var name = Py.Get(payload, "name") is { } n ? Py.Str(n) : "";
                var id = Py.Str(callRaw);
                if (name.EndsWith("request_user_input_async", StringComparison.Ordinal) && m.Pop(key, id) is { } wait)
                    m.Waits[(key, "async-" + id)] = wait;
            }
            else if (typ is "function_call_output" or "custom_tool_call_output") Clear(call, fallback: true);
        }

        private void OnCodexEvent(string? typ, string? call)
        {
            switch (typ)
            {
                case "request_user_input" or "exec_approval_request" or "apply_patch_approval_request":
                    Wait(typ == "request_user_input" ? "question" : "approval", call);
                    break;
                case "user_message":
                    UserMessage(Py.Get(payload, "message"), kinds: null);
                    break;
                case "task_started" or "turn_started":
                    Notice("work", action: "start");
                    break;
                case "turn_aborted" or "task_complete" or "turn_complete":
                    m.active.Remove(key);
                    ClearAll(keepAsync: typ != "turn_aborted");
                    if (typ != "turn_aborted") Notice("done");
                    break;
            }
        }

        /// <summary>Older Codex logs only carry running totals: credit the growth once, unless the session has receipts.</summary>
        private void LegacyTokens()
        {
            var info = Py.Get(payload, "info");
            var total = PyNum.From(Py.Get(Py.Get(info, "total_token_usage"), "output_tokens"));
            if (total is not { Kind: NumKind.Int } sum) return;
            var lastRaw = Py.Get(Py.Get(info, "last_token_usage"), "output_tokens");
            if ((lastRaw is null ? PyNum.Int(0) : PyNum.From(lastRaw)) is not { } last) return;
            var previous = m.ceiling.TryGetValue(key, out var ceiling) ? ceiling : PyNum.Max(PyNum.Int(0), sum - last);
            if (!m.modern.Contains(key) && sum > previous)
                Eat("total-" + sum.Integer, PyNum.Min(last, sum - previous).AsInt);
            m.ceiling[key] = sum;
        }

        private void OnClaude()
        {
            var message = Py.Get(obj, "message");
            if (Py.Truthy(message) && !Py.IsObject(message)) return;   // `obj.get("message") or {}` must be a dict
            if (record == "assistant")
            {
                Encounter(false);
                m.active[key] = at;
                Eat(Py.Get(message, "id"), IntOrZero(Py.Get(Py.Get(message, "usage"), "output_tokens")));
                if (Py.Get(message, "content") is { ValueKind: JsonValueKind.Array } blocks)
                    foreach (var block in blocks.EnumerateArray())
                        if (Py.AsString(Py.Get(block, "type")) == "tool_use")
                            Tool(Py.Get(block, "name"), Py.CallId(Py.Get(block, "id")));
                if (Py.AsString(Py.Get(message, "stop_reason")) == "end_turn")
                {
                    ClearAll();
                    Notice("done");
                }
            }
            else if (record == "user") OnClaudeUser(Py.Get(message, "content"));
        }

        private void OnClaudeUser(JsonElement? content)
        {
            var results = content is { ValueKind: JsonValueKind.Array } list
                ? list.EnumerateArray().Where(b => Py.AsString(Py.Get(b, "type")) == "tool_result").ToArray()
                : [];
            if (results.Length > 0)
            {
                foreach (var result in results) Clear(Py.CallId(Py.Get(result, "tool_use_id")), fallback: true);
            }
            else if (!Py.Truthy(Py.Get(obj, "isMeta")) && !Py.Truthy(Py.Get(obj, "isSidechain")) && Py.Truthy(content))
            {
                Encounter(!Py.Truthy(Py.Get(obj, "parentUuid")));
                Reply();
                ClearAll();
                Notice("work", action: "start");
            }
        }

        private static long? IntOrZero(JsonElement? amount) => amount is null ? 0 : PyNum.From(amount)?.AsInt;

        [GeneratedRegex(@"^[0-9a-f]{64}\z")]
        private static partial Regex Digest();
    }
}
