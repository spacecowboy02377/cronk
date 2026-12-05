using System.Diagnostics;
using System.Text.Json;
using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>tests/test_companion.py: the Watcher over real files and processes, with the same values.</summary>
public class WatcherTests
{
    readonly SessionModel pet = new(Ledger.InMemory());

    [Fact] public void ExistingLogsNewRecordsAndPartialRotation()
    {
        var home = Temp();
        var now = Now();
        var log = Path.Combine(home, ".claude", "projects", "project", "claude.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        static string Record(string msg, double at) => JsonSerializer.Serialize(new
        {
            type = "assistant", timestamp = at, sessionId = "c", cwd = "/repo",
            message = new { id = msg, usage = new { output_tokens = 120 } },
        });
        File.WriteAllText(log, Record("past", now - 10) + "\n");
        var w = new Watcher(SessionRoots.UnderHome(home), pet, now);
        w.Discover(now);
        Assert.Equal(0, w.Poll(now).Total);
        File.AppendAllText(log, Record("new", now + 1));
        Assert.Equal(0, w.Poll(now + 1).Total);
        File.AppendAllText(log, "\n");
        Assert.Equal(120, w.Poll(now + 2).Total);
        File.Move(log, Path.ChangeExtension(log, ".old"));
        File.WriteAllText(log, Record("new", now + 1) + "\n" + Record("after", now + 3) + "\n");
        Assert.Equal(240, w.Poll(now + 3).Total);
    }

    [Fact] public void AClosedClaudeSessionStopsWaiting()
    {
        // Closing a terminal kills Claude Code without a SessionEnd hook, and the logs the reader replays still show its
        // approval. Claude Code keeps <config>/sessions/<pid>.json while a session runs. A wait is dropped once the process
        // that owned its session has exited, or, replayed from old logs, when no running session holds it. A live wait
        // with no owner on record (its id changed under /clear or --resume) is kept: dropping a real prompt is worse than a
        // stale one. Without that folder nothing is dropped.
        var home = Temp();
        var now = Now();
        var w = new Watcher(SessionRoots.UnderHome(home), pet, now - 60);
        void Ask(string session, double at, bool live = true) =>
            pet.Handle("Claude", session, J($$"""{"hook_event_name": "PermissionRequest", "session_id": "{{session}}"}"""), at, live);
        foreach (var session in new[] { "open", "closed", "cleared", "owned" }) Ask(session, now - 30);
        Ask("history", now - 3600, live: false);
        pet.Handle("Codex", "codex", J("""{"type": "event_msg", "payload": {"type": "exec_approval_request", "call_id": "x"}}"""), now - 30, true);
        string[] Waiting(double at) => [.. w.Poll(at).Waiting.Select(x => x.Session).Order(StringComparer.Ordinal)];
        Assert.Equal(["cleared", "closed", "codex", "history", "open", "owned"], Waiting(now));   // no sessions folder: keep all
        var sessions = Path.Combine(home, ".claude", "sessions");
        Directory.CreateDirectory(sessions);
        // Held, so Windows can't hand their ids to new processes before the check ends.
        using var gone = Child(seconds: 0);
        gone.WaitForExit();
        using var child = Child(seconds: 30);
        try
        {
            void Owner(int pid, string session) =>
                File.WriteAllText(Path.Combine(sessions, $"{pid}.json"), JsonSerializer.Serialize(new { pid, sessionId = session }));
            Owner(Environment.ProcessId, "open");
            Owner(gone.Id, "closed");                                                           // dead
            Owner(child.Id, "owned");
            Assert.Equal(["cleared", "codex", "open", "owned"], Waiting(now));
            child.Kill();
            child.WaitForExit();
            File.Delete(Path.Combine(sessions, $"{child.Id}.json"));                            // its owner exits
            Assert.Equal(["cleared", "codex", "open"], Waiting(now + 1));
            Assert.Equal(["cleared", "codex", "open"], Waiting(now + 3600));                    // no owner on record: kept
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }
    }

    /// <summary>A process that lives for <paramref name="seconds"/> (Python's <c>sleep 30</c>).</summary>
    static Process Child(int seconds)
    {
        var start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("ping", $"-n {seconds + 1} 127.0.0.1")
            : new ProcessStartInfo("sleep", seconds.ToString());
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardOutput = true;
        return Process.Start(start)!;
    }

    // Beyond the Python checks.

    [Fact] public void OldFilesAndOldRecordsAreIgnored()
    {
        var home = Temp();
        var now = Now();
        var folder = Path.Combine(home, ".claude", "projects", "p");
        Directory.CreateDirectory(folder);
        var stale = Path.Combine(folder, "stale.jsonl");
        File.WriteAllText(stale, """{"type":"assistant","sessionId":"s","message":{"id":"m","usage":{"output_tokens":5}}}""" + "\n");
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddDays(-2));
        var fresh = Path.Combine(folder, "fresh.jsonl");
        File.WriteAllText(fresh, """{"type":"assistant","timestamp":AT,"sessionId":"t","message":{"id":"m","usage":{"output_tokens":5}}}"""
            .Replace("AT", Num(now - 90000)) + "\n");
        var w = new Watcher(SessionRoots.UnderHome(home), pet, now - 100000);
        w.Discover(now);
        Assert.Equal(["fresh.jsonl"], w.Streams.Select(Path.GetFileName));
        Assert.Equal(0, w.Poll(now).Total);   // its only record is more than a day old
    }

    [Fact] public void CodexSessionsAreNamedByTheirIdAndProject()
    {
        var home = Temp();
        var now = Now();
        var day = Path.Combine(home, ".codex", "sessions", "2026", "12", "04");
        Directory.CreateDirectory(day);
        const string id = "0199a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
        File.WriteAllLines(Path.Combine(day, $"rollout-2026-12-04T10-00-00-{id}.jsonl"),
        [
            """{"timestamp":"2026-12-04T10:00:00.000Z","type":"session_meta","payload":{"id":"x","cwd":"C:\\work\\pond"}}""",
            """{"timestamp":AT,"type":"event_msg","payload":{"type":"exec_approval_request","call_id":"c"}}""".Replace("AT", Num(now)),
        ]);
        var w = new Watcher(SessionRoots.UnderHome(home), pet, now - 60);
        w.Discover(now);
        var wait = Assert.Single(w.Poll(now).Waiting);
        Assert.Equal(("Codex", id, "pond", "approval"), (wait.Source, wait.Session, wait.Project, wait.Reason));
    }

    [Fact] public void RelayedSignalsJoinTheBatchInTimeOrder()
    {
        var w = new Watcher(SessionRoots.UnderHome(Temp()), pet, 100);
        var ask = J("""{"hook_event_name":"PermissionRequest","session_id":"s","tool_use_id":"T","cwd":"pond"}""");
        var done = J("""{"hook_event_name":"PostToolUse","session_id":"s","tool_use_id":"T"}""");
        var update = w.Poll(200, [new SessionRecord(150, "Claude", "s", done), new SessionRecord(140, "Claude", "s", ask)]);
        Assert.Empty(update.Waiting);
        Assert.Equal(["reply", "work"], update.Events.Select(e => e.Kind));
    }
}
