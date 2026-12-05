using System.Collections.Concurrent;
using System.Text;
using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>The reader's loop (bridge/companion.py, <c>run</c>) and its life in the app (Sources/Desktop.swift, <c>startReader</c>).</summary>
public class SessionReaderTests
{
    static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    [Fact] public void AReportIsSentWhenItChangesOrHasEvents()
    {
        using var ledger = Ledger.InMemory();
        var loop = new SessionLoop(SessionRoots.UnderHome(Temp()), ledger, since: 100);
        Assert.NotNull(loop.Step(100, []));                                                   // the first report
        Assert.Null(loop.Step(101, []));                                                      // nothing new
        var ask = Bytes("""{"hook_event_name":"PermissionRequest","session_id":"s","source":"Claude","ts":101.5}""");
        Assert.Single(loop.Step(102, [ask])!.Waiting);
        Assert.Null(loop.Step(103, []));
        var start = Bytes("""{"hook_event_name":"UserPromptSubmit","session_id":"t","source":"Codex","ts":103.5}""");
        var update = loop.Step(104, [start])!;
        Assert.Equal(["reply", "work"], update.Events.Select(e => e.Kind));
        Assert.True(update.Busy);
        static byte[] Prompt(double ts) =>
            Bytes("""{"hook_event_name":"UserPromptSubmit","session_id":"t","source":"Codex","ts":TS}""".Replace("TS", Num(ts)));
        var again = loop.Step(105, [Prompt(104.9)])!;                                         // within 2 s: no second reply
        Assert.Equal(["work"], again.Events.Select(e => e.Kind));
        var same = loop.Step(106, [Prompt(105.5)]);
        Assert.Equal(again, same);                                                            // the same report again...
        Assert.NotNull(same);                                                                 // ...still sent: it has events
    }

    [Fact] public void OnlyWellFormedRelayMessagesCount()
    {
        var signals = SessionLoop.Signals(
        [
            Bytes("""{"hook_event_name":"Stop","session_id":"s","source":"Claude","ts":5}"""),
            Bytes("""{"hook_event_name":"Stop","session_id":"s","source":"Cursor","ts":5}"""),
            Bytes("""{"hook_event_name":"Stop","session_id":7,"source":"Codex","ts":5}"""),
            Bytes("""["Stop"]"""),
            Bytes("not json"),
            [.. Bytes("""{"hook_event_name":"Stop","session_id":"bad"""), 0xFF, .. Bytes("\",\"source\":\"Claude\"}")],
            Bytes("""{"hook_event_name":"Stop","session_id":"big","source":"Codex","pad":"PAD"}""".Replace("PAD", new string('x', 4096))),
        ]);
        var signal = Assert.Single(signals);
        Assert.Equal((5.0, "Claude", "s"), (signal.At, signal.Source, signal.Session));
    }

    [Fact] public void TheReaderRestartsOnceThenGoesOffline()
    {
        var runs = 0;
        var offline = new ManualResetEventSlim();
        using var reader = new SessionReader(new SessionReaderOptions
        {
            Roots = SessionRoots.UnderHome(Temp()),
            LedgerPath = Path.Combine(Temp(), "meals.json"),
            PipeName = null,
            Clock = () => { Interlocked.Increment(ref runs); throw new IOException("the disk is gone"); },
        });
        var updates = 0;
        reader.Updated += _ => updates++;
        reader.WentOffline += offline.Set;
        reader.Start();
        Assert.True(offline.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(reader.IsOffline);
        Assert.Equal(2, runs);                     // started, restarted once, then offline
        Assert.Equal(0, updates);
        Assert.IsType<IOException>(reader.LastError);
    }

    [Fact] public void AThrowingOfflineHandlerDoesNotTakeTheAppDown()
    {
        var offline = new ManualResetEventSlim();
        using var reader = new SessionReader(new SessionReaderOptions
        {
            Roots = SessionRoots.UnderHome(Temp()),
            LedgerPath = Path.Combine(Temp(), "meals.json"),
            PipeName = PipeName(),
            Clock = () => throw new IOException("the disk is gone"),
        });
        reader.WentOffline += () =>
        {
            offline.Set();
            throw new InvalidOperationException("the window is gone");
        };
        reader.Start();
        Assert.True(offline.Wait(TimeSpan.FromSeconds(5)));
        SpinWait.SpinUntil(() => reader.LastError is InvalidOperationException, TimeSpan.FromSeconds(5));
        Assert.IsType<InvalidOperationException>(reader.LastError);
        Assert.True(reader.IsOffline);
    }

    [Fact] public void ABrieflyLockedLedgerIsWaitedFor()
    {
        var path = Path.Combine(Temp(), "meals.json");
        using (var ledger = new Ledger(path)) ledger.Eat("r", 12);
        var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);   // an antivirus scan
        _ = Task.Delay(400).ContinueWith(_ => held.Dispose());
        using var reopened = new Ledger(path);
        Assert.Equal(12, reopened.Total);
    }

    [Fact] public void UpdatesArriveOnTheCallersContext()
    {
        var context = new QueueContext();
        var home = Temp();
        using var reader = new SessionReader(new SessionReaderOptions
        {
            Roots = SessionRoots.UnderHome(home),
            LedgerPath = Path.Combine(home, "meals.json"),
            PipeName = null,
            PollInterval = TimeSpan.FromSeconds(0.05),
        });
        var deliveredOn = -1;
        reader.Updated += _ => deliveredOn = Environment.CurrentManagedThreadId;
        reader.Start(context);
        Assert.True(context.Posts.TryTake(out var post, TimeSpan.FromSeconds(5)));
        post();
        Assert.Equal(Environment.CurrentManagedThreadId, deliveredOn);
        reader.Stop();
        Assert.False(reader.IsOffline);
    }

    [Fact] public void StoppingSavesTheLedger()
    {
        var home = Temp();
        var log = Path.Combine(home, ".claude", "projects", "p", "s.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        var ledgerPath = Path.Combine(home, "Cronk", "meals.json");
        var updates = new BlockingCollection<Update>();
        using (var reader = new SessionReader(new SessionReaderOptions
               {
                   Roots = SessionRoots.UnderHome(home), LedgerPath = ledgerPath, PipeName = null,
                   PollInterval = TimeSpan.FromSeconds(0.05), RescanSeconds = 0.05,
               }))
        {
            reader.Updated += updates.Add;
            reader.Start();
            Assert.True(updates.TryTake(out _, TimeSpan.FromSeconds(5)));
            File.WriteAllText(log, """{"type":"assistant","timestamp":TS,"message":{"id":"m","usage":{"output_tokens":9}}}""".Replace("TS", Num(Now() + 1)) + "\n");
            Update? fed = null;
            while (updates.TryTake(out var update, TimeSpan.FromSeconds(5)))
                if (update.Total == 9) { fed = update; break; }
            Assert.NotNull(fed);
        }
        using var ledger = new Ledger(ledgerPath);
        Assert.Equal(9, ledger.Total);
    }

    /// <summary>A UI thread stand-in: posts wait in a queue until the check runs them.</summary>
    sealed class QueueContext : SynchronizationContext
    {
        public BlockingCollection<Action> Posts { get; } = new();
        public override void Post(SendOrPostCallback d, object? state) => Posts.Add(() => d(state));
    }
}
