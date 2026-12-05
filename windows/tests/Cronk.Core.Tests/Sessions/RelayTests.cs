using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>tests/test_relay.py over a uniquely named pipe, with the same values, and the relay's own rules.</summary>
public class RelayTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    static JsonElement Receive(RelayServer server)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < Patience)
        {
            if (server.Drain(1) is [var message]) return J(Encoding.UTF8.GetString(message));
            Thread.Sleep(20);
        }
        throw new TimeoutException("nothing was relayed");
    }

    [Theory]
    [InlineData("/private/desk/pond", @"\private\desk\pond")]
    [InlineData(@"C:\private\desk\pond", @"C:\private\desk\pond")]
    public void NewClaudeChatSendsOnlyRoutingFields(string path, string normalised)
    {
        var name = PipeName();
        using var server = new RelayServer(name);
        server.Start();
        var hook = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["hook_event_name"] = "SessionStart", ["source"] = "startup", ["session_id"] = "s", ["cwd"] = path, ["prompt"] = "private prompt",
        });
        Assert.Equal(0, RelayClient.Run("Claude", new StringReader(hook), name));
        var relayed = Receive(server);
        Assert.Equal(("Claude", "startup", "pond"),
            (relayed.GetProperty("source").GetString(), relayed.GetProperty("startup").GetString(), relayed.GetProperty("cwd").GetString()));
        Assert.Equal(Sha256(normalised), relayed.GetProperty("folder_id").GetString());
        Assert.DoesNotContain("private", relayed.GetRawText());
        Assert.False(relayed.TryGetProperty("prompt", out _));
    }

    [Fact] public void TwoAppsCanRequestAndResolveIndependently()
    {
        var home = Temp();
        var name = PipeName();
        var updates = new BlockingCollection<Update>();
        using var reader = new SessionReader(new SessionReaderOptions
        {
            Roots = SessionRoots.UnderHome(home),
            LedgerPath = Path.Combine(home, "pet", "meals.json"),
            PipeName = name,
            PollInterval = TimeSpan.FromSeconds(0.1),
        });
        reader.Updated += updates.Add;
        reader.Start();
        Update Await(params string[] expect)
        {
            var watch = Stopwatch.StartNew();
            while (updates.TryTake(out var update, Patience - watch.Elapsed))
                if (update.Waiting.Select(w => w.Source).Order(StringComparer.Ordinal).SequenceEqual(expect)) return update;
            throw new TimeoutException("timed out waiting for " + string.Join(",", expect));
        }
        void Forward(string source, object hook) => RelayClient.Run(source, new StringReader(JsonSerializer.Serialize(hook)), name);

        Await();
        foreach (var source in new[] { "Codex", "Claude" })
            Forward(source, new { hook_event_name = "PermissionRequest", session_id = "same-id", tool_use_id = "T", cwd = "/work/pond", tool_input = new { text = "private" } });
        var report = Await("Claude", "Codex");
        Assert.DoesNotContain("private", JsonSerializer.Serialize(report));
        Forward("Codex", new { hook_event_name = "PostToolUse", session_id = "same-id", tool_use_id = "T" });
        Await("Claude");
        Forward("Claude", new { hook_event_name = "PostToolUseFailure", session_id = "same-id", tool_use_id = "T" });
        Assert.Equal(0, Await().Total);
    }

    // Beyond the Python checks.

    [Fact] public void TheRelayGivesUpQuicklyWhenCronkIsNotRunning()
    {
        var watch = Stopwatch.StartNew();
        Assert.Equal(0, RelayClient.Run("Claude", new StringReader("""{"hook_event_name":"Stop","session_id":"s"}"""), PipeName()));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(0.5), $"took {watch.Elapsed}");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("""{"cwd": 5}""")]
    [InlineData("")]
    public void TheRelaySwallowsEveryError(string stdin)
    {
        var name = PipeName();
        using var server = new RelayServer(name);
        server.Start();
        Assert.Equal(0, RelayClient.Run("Claude", new StringReader(stdin), name));
        Thread.Sleep(100);
        Assert.Empty(server.Drain(10));
    }

    [Fact] public void OnlyClaudeAndCodexAreRelayed()
    {
        var name = PipeName();
        using var server = new RelayServer(name);
        server.Start();
        Assert.Equal(0, RelayClient.Run("Cursor", new StringReader("""{"hook_event_name":"Stop","session_id":"s"}"""), name));
        Thread.Sleep(100);
        Assert.Empty(server.Drain(10));
    }

    [Fact] public void OnlyWhitelistedTextFieldsAreSent()
    {
        var message = RelayMessage.Build("Codex",
            """{"hook_event_name":"SessionStart","session_id":"s","tool_use_id":7,"call_id":"c","notification_type":"n","source":"startup","cwd":"C:\\a\\pond","tool_input":{"x":1}}""",
            now: 1234.5)!;
        var sent = J(Encoding.UTF8.GetString(message));
        Assert.Equal(["hook_event_name", "session_id", "call_id", "notification_type", "source", "ts", "cwd"],
            sent.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1234.5, sent.GetProperty("ts").GetDouble());
        Assert.Equal("Codex", sent.GetProperty("source").GetString());   // no startup or folder for Codex
    }

    [Fact] public void AnUnknownStartIsBlankAndARelativeFolderHasNoId()
    {
        var sent = J(Encoding.UTF8.GetString(RelayMessage.Build("Claude",
            """{"hook_event_name":"SessionStart","session_id":"s","source":"elsewhere","cwd":"pond"}""", 1)!));
        Assert.Equal("", sent.GetProperty("startup").GetString());
        Assert.False(sent.TryGetProperty("folder_id", out _));
    }

    [Fact] public void ManyHooksAtOnceAllArrive()
    {
        var name = PipeName();
        using var server = new RelayServer(name);
        server.Start();
        // Each relay is its own process: here each gets its own thread.
        var relays = Enumerable.Range(0, 24)
            .Select(i => new Thread(() => RelayClient.Run("Claude", new StringReader($$"""{"hook_event_name":"Stop","session_id":"s{{i}}"}"""), name)))
            .ToArray();
        foreach (var relay in relays) relay.Start();
        foreach (var relay in relays) relay.Join();
        var seen = new HashSet<string>();
        var watch = Stopwatch.StartNew();
        while (seen.Count < 24 && watch.Elapsed < Patience)
        {
            foreach (var message in server.Drain(128)) seen.Add(J(Encoding.UTF8.GetString(message)).GetProperty("session_id").GetString()!);
            Thread.Sleep(20);
        }
        Assert.True(24 == seen.Count, $"{seen.Count} of 24 arrived; last server error: {server.LastError}");
    }
}
