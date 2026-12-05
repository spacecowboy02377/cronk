using System.Text.Json;

namespace Cronk.Core.Sessions;

/// <summary>A record to read: from a transcript or relayed from a hook, at its own time.</summary>
public readonly record struct SessionRecord(double At, string Source, string Session, JsonElement Record);

/// <summary>
/// Follows every recent transcript and feeds the records to the model in time order (bridge/companion.py,
/// <c>Watcher</c>). Times are seconds since 1970 and are passed in, so checks can drive simulated time.
/// </summary>
public sealed class Watcher(SessionRoots roots, SessionModel model, double since, Func<int, bool>? isAlive = null)
{
    /// <summary>Files and records older than a day are left alone.</summary>
    public const double Day = 86400;

    /// <summary>Seconds a new prompt may beat its session's file in <c>&lt;config&gt;\sessions</c>.</summary>
    public const double Grace = 10;

    private readonly OrderedDictionary<string, Tail> streams = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<int, bool> alive = isAlive ?? ProcessLiveness.IsAlive;

    public SessionModel Model { get; } = model;

    /// <summary>When the reader started: records from before it rebuild state without raising events.</summary>
    public double Since { get; } = since;

    /// <summary>The transcripts being followed.</summary>
    public IReadOnlyList<string> Streams => [.. streams.Keys];

    /// <summary>Starts following transcripts modified within the last day. A file is "existing" when created before <see cref="Since"/>.</summary>
    public void Discover(double now)
    {
        foreach (var (path, source) in roots.Candidates())
        {
            if (streams.ContainsKey(path)) continue;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || UnixClock.Of(info.LastWriteTimeUtc) < now - Day) continue;
                var existing = UnixClock.Of(info.CreationTimeUtc) < Since;
                streams[path] = new Tail(path, source, existing);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // It vanished or is locked between the listing and the open: the next scan tries again.
            }
        }
    }

    /// <summary>Reads what is new, handles it with <paramref name="signals"/> from the relay, and reports.</summary>
    public Update Poll(double now, IEnumerable<SessionRecord>? signals = null)
    {
        var batch = new List<SessionRecord>(signals ?? []);
        foreach (var (path, stream) in streams.ToArray())
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || UnixClock.Of(info.LastWriteTimeUtc) < now - Day)
                {
                    streams.Remove(path);
                    continue;
                }
                batch.AddRange(Records(stream, now));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                streams.Remove(path);         // gone or unreadable: the next scan finds it again if it comes back
            }
        }
        Model.ClearEvents();
        foreach (var record in batch.OrderBy(r => r.At))
            Model.Handle(record.Source, record.Session, record.Record, record.At, record.At >= Since);
        foreach (var expired in Model.Waits.Where(w => w.Value.At < now - Day).Select(w => w.Key).ToArray())
            Model.Waits.Remove(expired);
        DropClosedClaudeWaits(now);
        return Model.Report(now);
    }

    private IEnumerable<SessionRecord> Records(Tail stream, double now)
    {
        var found = new List<SessionRecord>();
        foreach (var obj in stream.Read())
        {
            var at = SessionText.Stamp(Py.Has(obj, "timestamp") ? Py.Get(obj, "timestamp") : Py.Get(obj, "ts"));
            if (at < now - Day) continue;
            var id = Py.Or(Py.Get(obj, "sessionId"), Py.Get(obj, "session_id"));
            var session = Py.Truthy(id) ? Py.Str(id) : stream.Session;
            var key = new SessionKey(stream.Source, session);
            if (stream.Background) Model.Background.Add(key);
            if (stream.Project.Length > 0) Model.Names[key] = stream.Project;
            found.Add(new SessionRecord(at, stream.Source, session, obj));
        }
        return found;
    }

    /// <summary>
    /// Closing a terminal kills Claude Code without a SessionEnd hook, and replayed logs still show its prompt. A Claude
    /// wait is dropped once the process that owned its session has exited, or, replayed from old logs, when no running
    /// session holds it. A live wait with no owner on record (its id changed under /clear or --resume) is kept: dropping
    /// a real prompt is worse than a stale one.
    /// </summary>
    private void DropClosedClaudeWaits(double now)
    {
        var claude = Model.Waits.Where(w => w.Value.Source == "Claude").Select(w => w.Key).ToArray();
        if (claude.Length == 0 || roots.ClaudeSessionOwners() is not { } owners) return;
        foreach (var key in claude)
        {
            var wait = Model.Waits[key];
            int? pid = owners.TryGetValue(wait.Session, out var p) ? p : null;
            if (pid is { } owner && alive(owner))
            {
                Model.Waits[key] = wait with { Owner = owner };
                continue;
            }
            var exited = pid is not null || (wait.Owner is { } recorded && !alive(recorded));
            var ghost = !wait.Live && wait.At < now - Grace;
            if (exited || ghost) Model.Waits.Remove(key);
        }
    }
}
