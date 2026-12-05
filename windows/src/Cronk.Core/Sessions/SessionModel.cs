using System.Text.Json;

namespace Cronk.Core.Sessions;

/// <summary>Which session a record belongs to.</summary>
public readonly record struct SessionKey(string Source, string Session);

/// <summary>A request waiting on you, as the reader tracks it (the Python's wait dict, owner pid included).</summary>
public sealed record PendingWait(
    string Source, string Session, string Project, string Reason, double At, string Request, bool Live, int? Owner);

/// <summary>
/// What the sessions are doing: <c>Companion</c> in bridge/companion.py. It reads one record at a time (a transcript line
/// or a relayed hook) and keeps the waits, the busy turns and the events since the last poll. Records are read for their
/// state only: no prompt or tool text is kept, and only project labels reach a report.
/// </summary>
public sealed partial class SessionModel(Ledger ledger)
{
    /// <summary>A turn counts as busy for half an hour after its last work or meal.</summary>
    public const double BusyWindow = 1800;

    internal static readonly HashSet<string> Ask = ["askuserquestion", "request_user_input", "request_user_input_async"];

    internal static readonly Dictionary<string, string> Tools = new()
    {
        ["read"] = "read", ["edit"] = "edit", ["write"] = "edit", ["multiedit"] = "edit", ["apply_patch"] = "edit",
        ["grep"] = "search", ["glob"] = "search", ["websearch"] = "search", ["webfetch"] = "search",
    };

    internal readonly Dictionary<SessionKey, string> Names = [];
    internal readonly OrderedDictionary<(SessionKey Key, string Call), PendingWait> Waits = new();
    internal readonly HashSet<SessionKey> Background = [];
    private readonly Dictionary<SessionKey, PyNum> ceiling = [];
    private readonly HashSet<SessionKey> modern = [];
    private readonly List<Activity> events = [];
    private readonly Dictionary<SessionKey, double> active = [];
    private readonly Dictionary<SessionKey, double> lastReply = [];
    private readonly Dictionary<SessionKey, double> opened = [];

    public Ledger Ledger { get; } = ledger;

    /// <summary>The events since they were last cleared (each poll clears them).</summary>
    public IReadOnlyList<Activity> Events => events;

    /// <summary>The waits, in the order they were first raised.</summary>
    public IReadOnlyList<PendingWait> Pending => [.. Waits.Values];

    public void ClearEvents() => events.Clear();

    /// <summary>What the UI gets: totals, waits oldest first, events, and whether any turn is busy.</summary>
    public Update Report(double? now = null)
    {
        var at = now ?? UnixClock.Now();
        var waiting = Waits.Values.OrderBy(w => w.At)
            .Select(w => new Waiting(w.Source, w.Session, w.Project, w.Reason, w.Request, w.At))
            .ToArray();
        var busy = active.Values.Any(a => a >= at - BusyWindow);
        return new Update(Ledger.Total, waiting, [.. events], busy);
    }

    /// <summary>Reads one record of <paramref name="source"/>'s <paramref name="session"/>, written at <paramref name="at"/>.</summary>
    /// <param name="live">False for records from before the reader started: they rebuild state but raise no events.</param>
    public void Handle(string source, string session, JsonElement record, double at, bool live) =>
        new Handling(this, source, session, record, at, live).Run();

    private void Emit(string kind, SessionKey key, string? action, long? amount) =>
        events.Add(new Activity(kind, key.Source, Names.GetValueOrDefault(key, ""), action, amount));

    private PendingWait? Pop(SessionKey key, string call)
    {
        if (!Waits.Remove((key, call), out var wait)) return null;
        return wait;
    }
}
