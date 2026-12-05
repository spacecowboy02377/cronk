using System.Text.Json;
using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>tests/test_companion.py, <c>EventTests</c>: the rules for each record, with the same values.</summary>
public class SessionModelTests
{
    SessionModel pet = new(Ledger.InMemory());

    void Send(string source, string record, string session = "s", bool live = true) =>
        pet.Handle(source, session, J(record), Now(), live);

    static string ReportJson(Update update) => JsonSerializer.Serialize(update);

    [Fact] public void CodexDualUsageAndLegacyRepeats()
    {
        const string response = """{"type": "token_usage_record", "payload": {"response_id": "r", "usage": {"output_tokens": 90, "input_tokens": 990, "reasoning_output_tokens": 28}}}""";
        static string Legacy(int total) =>
            """{"type": "event_msg", "payload": {"type": "token_count", "info": {"total_token_usage": {"output_tokens": TOTAL}, "last_token_usage": {"output_tokens": 90}}}}"""
                .Replace("TOTAL", total.ToString());
        foreach (var entry in new[] { response, Legacy(990), response, Legacy(990) }) Send("Codex", entry);
        Assert.Equal(90, pet.Ledger.Total);
        Send("Codex", Legacy(990), "old", live: false);
        Send("Codex", Legacy(990), "old");
        Send("Codex", Legacy(990 + 90), "old");
        Send("Codex", Legacy(990 + 90), "old");
        Assert.Equal(180, pet.Ledger.Total);
    }

    [Fact] public void ClaudePartialUpdatesAndRelaunch()
    {
        var db = Path.Combine(Temp(), "xp.json");
        pet = new SessionModel(new Ledger(db));
        void Output(int amount, bool live) =>
            Send("Claude", """{"type":"assistant", "message":{"id":"same","usage":{"output_tokens":AMOUNT}}}""".Replace("AMOUNT", amount.ToString()), live: live);
        Output(40, false);
        Output(40, true);
        Output(60, true);
        Assert.Equal(20, pet.Ledger.Total);
        pet.Ledger.Dispose();
        pet = new SessionModel(new Ledger(db));
        Output(60, false);
        Output(100, true);
        Output(100, true);
        Assert.Equal(60, pet.Ledger.Total);
        pet.Ledger.Dispose();
    }

    [Fact] public void ParallelWaitsAndAsyncAck()
    {
        Send("Claude", """{"hook_event_name":"PermissionRequest","tool_use_id":"A","cwd":"/code/Rocket"}""");
        Send("Claude", """{"hookEvent":"PermissionRequest"}""");
        Send("Codex", """{"type":"response_item","payload":{"type":"function_call","name":"request_user_input_async","call_id":"Q"}}""");
        Send("Codex", """{"type":"response_item","payload":{"type":"function_call_output","call_id":"Q"}}""");
        Send("Claude", """{"hook_event_name":"PostToolUse","tool_use_id":"different"}""");
        Assert.Equal(2, pet.Pending.Count);
        Send("Claude", """{"hook_event_name":"PostToolUse","tool_use_id":"A"}""");
        Assert.Equal(["Codex"], pet.Pending.Select(w => w.Source));
        Send("Codex", """{"type":"event_msg","payload":{"type":"user_message"}}""");
        Assert.Empty(pet.Pending);
    }

    [Fact] public void SamePermissionKeepsIdentityWhenRicherHookArrives()
    {
        Send("Claude", """{"hookEvent":"PermissionRequest"}""");
        var first = pet.Report().Waiting[0];
        Send("Claude", """{"hook_event_name":"PermissionRequest","tool_use_id":"A"}""");
        Send("Claude", """{"hook_event_name":"PermissionRequest","tool_use_id":"A"}""");
        var identified = pet.Report().Waiting[0];
        Assert.Equal((first.Request, first.At), (identified.Request, identified.At));
        Send("Claude", """{"hook_event_name":"PermissionRequest","tool_use_id":"B"}""");
        Assert.Equal(2, pet.Report().Waiting.Select(w => w.Request).Distinct().Count());
    }

    [Fact] public void ClaudeQuestionResolvesOnlyMatchingTool()
    {
        Send("Claude", """{"type":"assistant","cwd":"/private/pond","message":{"content":[{"type":"tool_use","name":"AskUserQuestion","id":"Q","input":{"questions":["secret?"]}}]}}""");
        Assert.Equal("pond", pet.Report().Waiting[0].Project);
        Assert.DoesNotContain("secret", ReportJson(pet.Report()));
        Send("Claude", """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"X"}]}}""");
        Assert.NotEmpty(pet.Pending);
        Send("Claude", """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"Q"}]}}""");
        Assert.Empty(pet.Pending);
    }

    [Fact] public void CodingEntrancesAndReplays()
    {
        void Meta(string sid, string folder, bool live = true) =>
            Send("Codex", """{"type":"session_meta","payload":{"cwd":"FOLDER"}}""".Replace("FOLDER", folder), sid, live);
        Meta("old", "/first/pond", false);
        Meta("new", "/first/pond");
        Meta("new", "/first/pond");
        Meta("elsewhere", "/second/pond");
        Assert.Equal(["new_chat", "new_project"], pet.Events.Select(e => e.Kind));
        pet.ClearEvents();
        Send("Claude", """{"type":"user","cwd":"/first/pond","message":{"content":"hi"}}""", "c");
        Assert.Equal(["new_chat", "work"], pet.Events.Select(e => e.Kind));
        Assert.True(pet.Report().Busy);
        Send("Claude", """{"hook_event_name":"Stop"}""", "c");
        Assert.False(pet.Report().Busy);
    }

    [Fact] public void ActualDesktopReplyResolvesOneQuestion()
    {
        void Record(string payload, double at, string typ = "response_item") =>
            pet.Handle("Codex", "desktop", J($$"""{"type":"{{typ}}","payload":{{payload}}}"""), at, true);
        foreach (var (at, call) in new[] { (1.0, "A"), (2.0, "A"), (3.0, "B") })
            Record($$"""{"type":"function_call","name":"functions.request_user_input_async","call_id":"{{call}}"}""", at);
        Assert.Equal([1.0, 3.0], pet.Report().Waiting.Select(w => w.At!.Value));
        Record("""{"type":"task_complete"}""", 4, "event_msg");
        Record("""{"type":"message","role":"user","content":[{"text":"<environment_context>…"}]}""", 5);
        Assert.Equal(2, pet.Pending.Count);
        var body = JsonSerializer.Serialize(new[] { new { questionItemId = JsonSerializer.Serialize(new object[] { "request_user_input_async", "A", 0 }), answer = "yes" } });
        var text = JsonSerializer.Serialize("<send_user_message_question_reply>" + body + "</send_user_message_question_reply>");
        Record($$"""{"type":"message","role":"user","content":[{"text":{{text}}}]}""", 6);
        Assert.Equal(["B"], pet.Report().Waiting.Select(w => w.Request));
        Assert.Single(pet.Events, e => e.Kind == "reply");
        Assert.DoesNotContain("answer", ReportJson(pet.Report()));
        Assert.True(pet.Report(now: 7).Busy);
        Record("""{"type":"turn_complete"}""", 8, "event_msg");
        Assert.False(pet.Report(now: 8).Busy);
    }

    [Fact] public void WorkerNeverRaisesAHumanGreetingOrAlert()
    {
        Send("Codex", """{"type":"session_meta","payload":{"source":{"subagent":{}},"cwd":"/work/pond"}}""");
        Send("Codex", """{"type":"event_msg","payload":{"type":"task_started"}}""");
        Send("Codex", """{"type":"event_msg","payload":{"type":"request_user_input","id":"q"}}""");
        Assert.False(pet.Events.Count > 0 || pet.Pending.Count > 0 || pet.Report().Busy == true);
    }

    // Beyond the Python checks: rules the port must keep.

    [Fact] public void ACutEmojiIsReadAsPythonReadsIt()
    {
        // JavaScript's JSON.stringify writes half of a cut surrogate pair as an escape; Python keeps it as a lone char,
        // which label() then drops as unprintable.
        Send("Claude", """{"type":"user","cwd":"/work/po\ud83dnd","message":{"content":"hi \ud83d"}}""");
        Assert.Contains(("new_project", "pond"), pet.Events.Select(e => (e.Kind, e.Project)));
        Assert.Contains("work", pet.Events.Select(e => e.Kind));
    }

    [Fact] public void ACutEmojiInADesktopReplyRouteIsReadAsText()
    {
        pet.Handle("Codex", "desktop", J("""{"type":"response_item","payload":{"type":"function_call","name":"functions.request_user_input_async","call_id":"A"}}"""), 1, true);
        var body = """[{"questionItemId":"[\"request_user_input_async\",\"\\ud83d\",0]"}]""";
        var text = JsonSerializer.Serialize("<send_user_message_question_reply>" + body + "</send_user_message_question_reply>");
        pet.Handle("Codex", "desktop", J($$$"""{"type":"response_item","payload":{"type":"message","role":"user","content":[{"text":{{{text}}}}]}}"""), 2, true);
        Assert.Single(pet.Pending);                           // "async-\ud83d" isn't A's
        Assert.Single(pet.Events, e => e.Kind == "reply");
    }

    [Fact] public void ToolWorkAndMealsReachTheUpdateAsLabelsAndCounts()
    {
        Send("Claude", """{"type":"assistant","cwd":"C:\\Users\\me\\pond","message":{"id":"m1","usage":{"output_tokens":7},"content":[{"type":"tool_use","name":"Edit","id":"e","input":{"file_path":"C:\\secret.txt"}}]}}""");
        var update = pet.Report();
        Assert.Equal(7, update.Total);
        Assert.Equal([new Activity("meal", "Claude", "pond", Amount: 7), new Activity("work", "Claude", "pond", "edit")], update.Events);
        Assert.DoesNotContain("secret", ReportJson(update));
    }

    [Fact] public void AFinishedTurnClearsItsWaitsAndSaysDone()
    {
        Send("Claude", """{"type":"assistant","message":{"content":[{"type":"tool_use","name":"AskUserQuestion","id":"Q"}]}}""");
        Send("Claude", """{"type":"assistant","message":{"stop_reason":"end_turn"}}""");
        Assert.Empty(pet.Pending);
        Assert.Equal("done", pet.Events[^1].Kind);
    }

    [Fact] public void ANotificationHookWaitsForApprovalOrAnAnswer()
    {
        Send("Claude", """{"hook_event_name":"Notification","notification_type":"permission_prompt"}""", "a");
        Send("Claude", """{"hook_event_name":"Notification","notification_type":"elicitation_dialog"}""", "b");
        Send("Claude", """{"hook_event_name":"Notification","notification_type":"idle_prompt"}""", "c");
        Assert.Equal(["approval", "question"], pet.Report().Waiting.Select(w => w.Reason));
    }

    [Fact] public void AMalformedReplyStopsWithoutGreeting()
    {
        Send("Codex", """{"type":"response_item","payload":{"type":"function_call","name":"request_user_input_async","call_id":"A"}}""");
        Send("Codex", """{"type":"response_item","payload":{"type":"message","role":"user","content":[{"text":"<send_user_message_question_reply>{nope</send_user_message_question_reply>"}]}}""");
        Assert.Single(pet.Pending);
        Assert.DoesNotContain(pet.Events, e => e.Kind == "reply");
    }
}
