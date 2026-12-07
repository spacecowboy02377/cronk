using System.Text;
using System.Text.Json;
using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>tests/test_hermes.py: Hermes Agent's shell hooks reach Cronk as the Claude hooks they stand for, and connecting
/// Hermes adds and removes only Cronk's hooks and approvals, in every profile.</summary>
public class HermesTests
{
    const string Exe = @"C:\Users\me\Apps\Cronk\Cronk.exe";
    const string Windows = "\"" + Exe + "\" --relay Hermes";
    const string OldWindows = "\"C:\\Users\\me\\Downloads\\Cronk\\Cronk.exe\" --relay Hermes";
    const string Mac = "/bin/sh -c '/usr/bin/python3 \"$0\" Hermes 2>/dev/null || true' /Applications/Cronk.app/Contents/Resources/bridge/relay.py";

    static string Hook(string evt, string extra = "", string profile = "\"wintermaul\"", string session = "local-1") =>
        "{\"hook_event_name\":\"" + evt + "\",\"tool_name\":null,\"tool_input\":null,\"session_id\":\"" + session
        + "\",\"cwd\":\"C:\\\\Users\\\\me\",\"profile\":" + profile + ",\"extra\":{\"kanban_task_id\":null" + extra + "}}";

    static JsonElement? Relayed(string hook) =>
        RelayMessage.Build("Hermes", hook, Now()) is { } bytes ? J(Encoding.UTF8.GetString(bytes)) : null;

    static string? Field(JsonElement message, string name) => message.TryGetProperty(name, out var v) ? v.GetString() : null;

    [Theory]
    [InlineData("on_session_start", "", "SessionStart", null, null)]
    [InlineData("pre_llm_call", "", "UserPromptSubmit", null, null)]
    [InlineData("post_tool_call", "", "PostToolUse", null, null)]
    [InlineData("on_human_input_request", ",\"kind\":\"approval\",\"request_id\":\"r1\"", "PermissionRequest", "r1", null)]
    [InlineData("on_human_input_request", ",\"kind\":\"clarify\",\"request_id\":\"r2\"", "Notification", "r2", "elicitation_dialog")]
    [InlineData("on_human_input_resolved", ",\"kind\":\"clarify\",\"request_id\":\"r2\",\"outcome\":\"answered\"", "PostToolUse", "r2", null)]
    [InlineData("on_session_end", ",\"completed\":true", "Stop", null, null)]
    [InlineData("on_session_end", ",\"interrupted\":true", "Interrupt", null, null)]
    public void EachHermesHookAsTheClaudeHookItStandsFor(string evt, string extra, string hook, string? request, string? notification)
    {
        var message = Relayed(Hook(evt, extra))!.Value;
        Assert.Equal((hook, request, notification), (Field(message, "hook_event_name"), Field(message, "tool_use_id"), Field(message, "notification_type")));
        Assert.Equal(("Hermes", "local-1", "wintermaul"), (Field(message, "source"), Field(message, "session_id"), Field(message, "cwd")));
        Assert.Equal(evt == "on_session_start" ? "startup" : null, Field(message, "startup"));
        Assert.False(message.TryGetProperty("folder_id", out _));
    }

    [Fact] public void OnlyRoutingFieldsLeaveTheHook()
    {
        var hook = Hook("pre_llm_call", ",\"user_message\":\"my secret prompt\"").Replace("\"tool_input\":null", "\"tool_input\":{\"path\":\"secret.txt\"}");
        Assert.DoesNotContain("secret", Relayed(hook)!.Value.GetRawText());
    }

    [Fact] public void WorkersSubagentsAndOtherEventsSendNothing()
    {
        Assert.Null(Relayed(Hook("pre_llm_call").Replace("\"kanban_task_id\":null", "\"kanban_task_id\":\"t_1\"")));
        Assert.Null(Relayed(Hook("pre_llm_call", ",\"parent_session_id\":\"local-0\"")));
        Assert.Null(Relayed(Hook("pre_llm_call").Replace("\"session_id\"", "\"parent_session_id\":\"local-0\",\"session_id\"")));
        Assert.Null(Relayed(Hook("post_api_request")));
        Assert.Null(Relayed("{}"));
    }

    [Fact] public void TheDefaultProfileIsCalledHermes()
    {
        Assert.Equal("hermes", Field(Relayed(Hook("pre_llm_call", profile: "\"default\""))!.Value, "cwd"));
        Assert.Equal("hermes", Field(Relayed(Hook("pre_llm_call", profile: "null"))!.Value, "cwd"));
    }

    [Fact] public void TheRelayCarriesAHermesHookOverThePipe()
    {
        var name = PipeName();
        using var server = new RelayServer(name);
        server.Start();
        Assert.Equal(0, RelayClient.Run("Hermes", new StringReader(Hook("on_human_input_request", ",\"kind\":\"approval\",\"request_id\":\"r9\"")), name));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        byte[]? message = null;
        while (message is null && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (server.Drain(1) is [var m]) message = m;
            else Thread.Sleep(20);
        }
        var signal = Assert.Single(SessionLoop.Signals([message!]));
        Assert.Equal(("Hermes", "local-1"), (signal.Source, signal.Session));
        Assert.Equal("PermissionRequest", Field(signal.Record, "hook_event_name"));
    }

    // ---- a Hermes session as the reader sees it ----

    readonly SessionModel pet = new(Ledger.InMemory());

    void Send(string hook, double? at = null)
    {
        var signal = Assert.Single(SessionLoop.Signals([RelayMessage.Build("Hermes", hook, at ?? Now())!]));
        pet.Handle(signal.Source, signal.Session, signal.Record, signal.At, true);
    }

    string[] Kinds()
    {
        var kinds = pet.Events.Select(e => e.Kind).ToArray();
        pet.ClearEvents();
        return kinds;
    }

    [Fact] public void ASessionGreetsWorksAsksAndFinishes()
    {
        Send(Hook("on_session_start"));
        Send(Hook("pre_llm_call"));
        Assert.Equal(["new_chat", "work"], Kinds());
        Assert.True(pet.Report().Busy);
        Send(Hook("on_human_input_request", ",\"kind\":\"approval\",\"request_id\":\"r1\""));
        var wait = Assert.Single(pet.Report().Waiting);
        Assert.Equal(("Hermes", "wintermaul", "approval"), (wait.Source, wait.Project, wait.Reason));
        Send(Hook("on_human_input_resolved", ",\"kind\":\"approval\",\"request_id\":\"r1\",\"outcome\":\"approved\""));
        Assert.Empty(pet.Report().Waiting);
        Send(Hook("on_human_input_request", ",\"kind\":\"clarify\",\"request_id\":\"r2\""));
        Assert.Equal("question", Assert.Single(pet.Report().Waiting).Reason);
        Send(Hook("on_human_input_resolved", ",\"kind\":\"clarify\",\"request_id\":\"r2\""));
        Assert.Empty(pet.Report().Waiting);
        Kinds();
        Send(Hook("on_session_end"));
        Assert.Equal(["done"], Kinds());
        Assert.False(pet.Report().Busy);
    }

    [Fact] public void ASecondPromptIsAReply()
    {
        Send(Hook("on_session_start"));
        Kinds();
        Send(Hook("pre_llm_call"), Now() + 10);
        Assert.Contains("reply", Kinds());
    }

    [Fact] public void AnInterruptedTurnKeepsNoWaitAndSaysNothing()
    {
        Send(Hook("on_human_input_request", ",\"kind\":\"approval\",\"request_id\":\"r1\""));
        Kinds();
        Send(Hook("on_session_end", ",\"interrupted\":true"));
        Assert.Empty(pet.Report().Waiting);
        Assert.Empty(Kinds());
    }

    // ---- connecting Hermes ----

    const string Config = """
        model:
          default: some-model
        hooks:
          # keep the screen awake while Hermes works
          pre_llm_call:
            - command: "C:/Users/me/AppData/Local/hermes/scripts/keep_awake.py start"
              timeout: 15
          on_session_end:
            - command: "C:/Users/me/AppData/Local/hermes/scripts/keep_awake.py stop"
              timeout: 15
        hooks_auto_accept: false
        security:
          redact_secrets: true

        """;

    const string Indentless = """
        hooks:
          pre_llm_call:
          - command: echo hi
            timeout: 15
        other: 1

        """;

    static string Lf(string text) => text.Replace("\r\n", "\n");

    [Theory]
    [InlineData(Config, false)]
    [InlineData(Config, true)]
    [InlineData(Indentless, false)]
    [InlineData("model: x\n", false)]
    [InlineData("model: x", false)]
    public void RoundTripKeepsEverythingElseByteForByte(string text, bool crlf)
    {
        text = crlf ? Lf(text).Replace("\n", "\r\n") : Lf(text);
        var once = HermesConnector.Edit(text, Windows, remove: false);
        Assert.NotEqual(text, once);
        Assert.Equal(once, HermesConnector.Edit(once, Windows, remove: false));
        Assert.Equal(text, HermesConnector.Edit(once, Windows, remove: true));
    }

    [Fact] public void AnEmptyHooksMapGoesWhenEmptiedAgain()
    {
        var once = HermesConnector.Edit("hooks: {}\nmodel: x\n", Windows, remove: false);
        Assert.StartsWith("hooks:\n  on_session_start:\n    - command: \"\\\"C:\\\\Users", once);
        Assert.Equal("model: x\n", HermesConnector.Edit(once, Windows, remove: true));
    }

    [Fact] public void EachEventGetsOneHookBesideTheOthers()
    {
        var text = HermesConnector.Edit(Lf(Config), Windows, remove: false);
        Assert.Equal(6, text.Split('\n').Count(l => l.Contains("--relay Hermes", StringComparison.Ordinal)));
        var keep = text.Split('\n').SkipWhile(l => l != "  pre_llm_call:").Skip(1).Take(4).ToArray();
        Assert.Equal(["    - command: \"C:/Users/me/AppData/Local/hermes/scripts/keep_awake.py start\"", "      timeout: 15",
                      "    - command: \"\\\"C:\\\\Users\\\\me\\\\Apps\\\\Cronk\\\\Cronk.exe\\\" --relay Hermes\"", "      timeout: 5"], keep);
        var indentless = HermesConnector.Edit(Lf(Indentless), Windows, remove: false).Split('\n');
        Assert.Contains("  - command: \"\\\"C:\\\\Users\\\\me\\\\Apps\\\\Cronk\\\\Cronk.exe\\\" --relay Hermes\"", indentless);
    }

    [Fact] public void AnotherCopyIsReplacedNotDoubled()
    {
        var old = HermesConnector.Edit(Lf(Config), OldWindows, remove: false);
        var updated = HermesConnector.Edit(old, Windows, remove: false);
        Assert.DoesNotContain("Downloads", updated);
        Assert.Equal(HermesConnector.Edit(Lf(Config), Windows, remove: false), updated);
    }

    [Theory]
    [InlineData("hooks: {pre_llm_call: [{command: x}]}\n")]
    [InlineData("hooks:\n  pre_llm_call: [{command: x}]\n")]
    [InlineData("hooks:\n- x\n")]
    public void HooksItCantReadAreLeftAlone(string text) =>
        Assert.Throws<HermesConnector.UnreadableException>(() => HermesConnector.Edit(text, Windows, remove: false));

    [Theory]
    [InlineData(Windows, true)]
    [InlineData(OldWindows, true)]
    [InlineData(Mac, true)]
    [InlineData("\"C:/Program Files/Cronk/Cronk.exe\" --relay Hermes", true)]
    [InlineData("/usr/bin/python3 /Applications/Cronk.app/Contents/Resources/bridge/relay.py Hermes", true)]
    [InlineData("C:/x/keep_awake.py start", false)]
    [InlineData("\"C:/x/Cronk.exe\" --relay Claude", false)]
    [InlineData("echo Hermes", false)]
    [InlineData("unbalanced ' quote", false)]
    public void WhichCommandsAreCronks(string command, bool cronk) => Assert.Equal(cronk, HermesConnector.IsCronk(command));

    [Fact] public void EveryProfileConnectsAndDisconnects()
    {
        var home = Temp();
        Directory.CreateDirectory(Path.Combine(home, "profiles", "work"));
        Directory.CreateDirectory(Path.Combine(home, "profiles", "empty"));
        File.WriteAllText(Path.Combine(home, "config.yaml"), Lf(Config));
        File.WriteAllText(Path.Combine(home, "profiles", "work", "config.yaml"), Lf(Indentless));
        const string other = """{"approvals": [{"event": "pre_llm_call", "command": "C:/x/keep_awake.py start", "approved_at": "then"}]}""";
        File.WriteAllText(Path.Combine(home, HermesConnector.AllowlistName), other);
        var connector = new HermesConnector(Exe, home);

        var outcome = connector.Connect();
        Assert.Equal([home, Path.Combine(home, "profiles", "work")], outcome.Profiles);
        Assert.Empty(outcome.Skipped);
        Assert.Equal(4, outcome.Changed.Count);
        Assert.True(connector.IsConnected());
        foreach (var profile in outcome.Profiles)
        {
            var approvals = J(File.ReadAllText(Path.Combine(profile, HermesConnector.AllowlistName))).GetProperty("approvals").EnumerateArray()
                .Where(a => HermesConnector.IsCronk(a.GetProperty("command").GetString()))
                .Select(a => (a.GetProperty("event").GetString(), a.GetProperty("command").GetString())).Order();
            Assert.Equal(HermesConnector.Events.Select(e => ((string?)e, (string?)Windows)).Order(), approvals);
        }
        Assert.Contains("keep_awake.py start", File.ReadAllText(Path.Combine(home, HermesConnector.AllowlistName)));

        Assert.Empty(connector.Connect().Changed);                    // twice: nothing changes
        connector.Disconnect();
        Assert.Equal(Lf(Config), File.ReadAllText(Path.Combine(home, "config.yaml")));
        Assert.Equal(Lf(Indentless), File.ReadAllText(Path.Combine(home, "profiles", "work", "config.yaml")));
        var left = J(File.ReadAllText(Path.Combine(home, HermesConnector.AllowlistName))).GetProperty("approvals");
        Assert.Equal(["C:/x/keep_awake.py start"], left.EnumerateArray().Select(a => a.GetProperty("command").GetString()));
        Assert.False(connector.IsConnected());
    }

    [Fact] public void AProfileItCantReadIsSkippedNotBroken()
    {
        var home = Temp();
        const string flow = "hooks: {pre_llm_call: [{command: x}]}\n";
        File.WriteAllText(Path.Combine(home, "config.yaml"), flow);
        var outcome = new HermesConnector(Exe, home).Connect();
        Assert.Single(outcome.Skipped);
        Assert.Equal(flow, File.ReadAllText(Path.Combine(home, "config.yaml")));
        Assert.False(File.Exists(Path.Combine(home, HermesConnector.AllowlistName)));
    }

    [Fact] public void NoHermesMeansNothingFound() => Assert.Empty(new HermesConnector(Exe, Temp()).Connect().Profiles);
}
