using System.Text.Json;

namespace Cronk.Core.Sessions;

public sealed partial class SessionModel
{
    private sealed partial class Handling
    {
        /// <summary>notice(): a worker (subagent) session only ever eats; work and meals keep a turn busy.</summary>
        private void Notice(string kind, string? action = null, long? amount = null)
        {
            if (InBackground && kind != "meal") return;
            if (kind is "work" or "meal" && !InBackground) m.active[key] = at;
            else if (kind == "done") m.active.Remove(key);
            if (live) m.Emit(kind, key, action, amount);
        }

        /// <summary>encounter(): the first record of a chat greets it, as a new project if its folder is new too.</summary>
        private void Encounter(bool announce)
        {
            if (InBackground) return;
            var firstChat = m.Ledger.First("chat", source + "/" + session);
            var digest = Py.AsString(Py.Get(obj, "folder_id"));
            var firstFolder = digest is not null && Digest().IsMatch(digest)
                ? m.Ledger.First("folder", "", digest)
                : Py.AsString(folder) is { } path && SessionText.IsAbsolute(path)
                  && m.Ledger.First("folder", SessionText.NormPath(path));
            if (announce && live && firstChat)
            {
                m.opened[key] = at;
                Notice(firstFolder ? "new_project" : "new_chat");
            }
        }

        /// <summary>reply(): prompt hooks and transcripts describe the same submission. A new chat gets its own greeting.</summary>
        private void Reply()
        {
            if (at - m.lastReply.GetValueOrDefault(key, -1e12) > 2 && at - m.opened.GetValueOrDefault(key, -1e12) > 5)
                Notice("reply");
            m.lastReply[key] = at;
        }

        /// <summary>wait(): a request keeps its first time and identity when a richer record of it arrives.</summary>
        private void Wait(string what, string? callId)
        {
            if (InBackground) return;
            var call = callId ?? "unidentified";
            if (call == "unidentified" && m.Waits.Any(w => w.Key.Key == key && w.Value.Reason == what)) return;
            var previous = m.Waits.TryGetValue((key, call), out var same) ? same
                : m.Waits.TryGetValue((key, "async-" + call), out var async) ? async : null;
            if (what == "approval" && previous is null) previous = m.Pop(key, "unidentified");
            if (m.Waits.ContainsKey((key, "async-" + call))) return;
            m.Waits[(key, call)] = new PendingWait(source, session, m.Names.GetValueOrDefault(key, ""), what,
                previous?.At ?? at, previous?.Request ?? call, live || previous?.Live == true, previous?.Owner);
        }

        /// <summary>clear(call, fallback): resolves one request (or the unidentified one); resolving counts as a reply.</summary>
        private void Clear(string? call, bool fallback = false)
        {
            var resolved = call is not null && m.Pop(key, call) is not null;
            if (fallback) resolved = m.Pop(key, "unidentified") is not null || resolved;
            if (resolved) Reply();
        }

        /// <summary>clear(): every wait of this session, optionally keeping the async dialogs still open.</summary>
        private void ClearAll(bool keepAsync = false)
        {
            var mine = m.Waits.Keys
                .Where(k => k.Key == key && !(keepAsync && k.Call.StartsWith("async-", StringComparison.Ordinal)))
                .ToList();
            foreach (var wait in mine) m.Waits.Remove(wait);
        }

        /// <summary>user_message(): Codex Desktop also uses role=user for environment and agent envelopes.</summary>
        private void UserMessage(JsonElement? content, JsonElement? kinds)
        {
            if (Py.Truthy(kinds) && !HasUserKind(kinds!.Value)) return;
            var value = content is { ValueKind: JsonValueKind.Array } blocks
                ? blocks.EnumerateArray().Select(b => Py.Get(b, "text")).FirstOrDefault(Py.Truthy)
                : content;
            var text = Py.AsString(value)?.TrimStart() ?? "";
            if (Envelopes.Any(e => text.StartsWith(e, StringComparison.Ordinal))) return;
            if (text.StartsWith(QuestionReply, StringComparison.Ordinal))
            {
                if (!ResolveAnswers(text)) return;
            }
            else ClearAll();
            Reply();
            Notice("work", action: "start");
        }

        /// <summary>The answers of a desktop question reply resolve their async dialogs. False where the Python gives up.</summary>
        private bool ResolveAnswers(string text)
        {
            var inner = text.Split('>', 2)[1];
            var end = inner.LastIndexOf('<');
            if (Parse(end >= 0 ? inner[..end] : inner) is not { } answers) return false;
            switch (answers.ValueKind)
            {
                case JsonValueKind.Array:
                    foreach (var answer in answers.EnumerateArray())
                    {
                        if (!Py.IsObject(answer) || !answer.TryGetProperty("questionItemId", out var id)) return false;
                        if (Py.AsString(id) is not { } routeText || Parse(routeText) is not { } route) return false;
                        if (route.ValueKind == JsonValueKind.Array && route.GetArrayLength() > 1)
                            Clear("async-" + Py.Str(route[1]));
                    }
                    return true;
                case JsonValueKind.Object: return !answers.EnumerateObject().Any();
                case JsonValueKind.String: return !Py.Truthy(answers);
                default: return false;
            }
        }

        private static bool HasUserKind(JsonElement kinds) => kinds.ValueKind switch
        {
            JsonValueKind.Array => kinds.EnumerateArray().Any(k => Py.AsString(k)?.StartsWith("user.", StringComparison.Ordinal) == true),
            JsonValueKind.Object => kinds.EnumerateObject().Any(p => p.Name.StartsWith("user.", StringComparison.Ordinal)),
            _ => false,
        };

        /// <summary>tool(): questions wait; known tools are work with a short action.</summary>
        private void Tool(JsonElement? name, string? call)
        {
            var text = Py.Truthy(name) ? Py.Str(name) : "";
            var shortName = text.Split('.')[^1].ToLowerInvariant();
            if (Ask.Contains(shortName)) Wait("question", call);
            else if (Tools.TryGetValue(shortName, out var action)) Notice("work", action: action);
        }

        /// <summary>eat(): output tokens, credited once per receipt.</summary>
        private void Eat(JsonElement? receipt, long? amount)
        {
            if (Py.Truthy(receipt)) Eat(Py.Str(receipt), amount);
        }

        private void Eat(string receipt, long? amount)
        {
            var delta = m.Ledger.Eat(source + "/" + session + "/" + receipt, amount, live);
            if (delta != 0) Notice("meal", amount: delta);
        }

        /// <summary><c>json.loads(text)</c>. A lone surrogate char in the text becomes U+FFFD; Python would keep it.</summary>
        private static JsonElement? Parse(string json) => Py.Parse(System.Text.Encoding.UTF8.GetBytes(json));
    }
}
