using System.Text.Json;

namespace Cronk.Core.Sessions;

/// <summary>
/// One turn of the reader (bridge/companion.py, <c>run</c>): rescan every few seconds, take the relayed hook events,
/// poll the transcripts, save the ledger, and hand back the report when it changed or has events.
/// </summary>
public sealed class SessionLoop
{
    /// <summary>Relayed messages taken per turn at most.</summary>
    public const int MaxSignals = 128;

    private static readonly string[] Sources = ["Codex", "Claude", "Hermes"];

    private readonly Watcher watcher;
    private readonly Ledger ledger;
    private readonly double rescanSeconds;
    private double nextScan;
    private Update? last;

    public SessionLoop(SessionRoots roots, Ledger ledger, double since, Func<int, bool>? isAlive = null, double rescanSeconds = 5)
    {
        this.ledger = ledger;
        this.rescanSeconds = rescanSeconds;
        watcher = new Watcher(roots, new SessionModel(ledger), since, isAlive);
    }

    /// <summary>Runs one turn at <paramref name="now"/>. Returns the report to send, or null when nothing changed.</summary>
    public Update? Step(double now, IEnumerable<byte[]> relayed)
    {
        if (now >= nextScan)
        {
            watcher.Discover(now);
            nextScan = now + rescanSeconds;
        }
        var report = watcher.Poll(now, Signals(relayed));
        ledger.TryFlush();                    // a locked file is written on a later turn
        if (report.Equals(last) && report.Events.Count == 0) return null;
        last = report;
        return report;
    }

    /// <summary>The relayed messages that name a known source and a session; the rest are ignored.</summary>
    public static IReadOnlyList<SessionRecord> Signals(IEnumerable<byte[]> relayed)
    {
        var signals = new List<SessionRecord>();
        foreach (var message in relayed)
        {
            if (message.Length > RelayPipe.MaxMessage || Py.Parse(message) is not { ValueKind: JsonValueKind.Object } obj) continue;
            var source = Py.AsString(Py.Get(obj, "source"));
            if (source is null || !Sources.Contains(source) || Py.AsString(Py.Get(obj, "session_id")) is not { } session) continue;
            signals.Add(new SessionRecord(SessionText.Stamp(Py.Get(obj, "ts")), source, session, obj));
        }
        return signals;
    }
}
