namespace Cronk.Core.Sessions;

/// <summary>A request waiting on you: an approval or a question (Sources/Companion.swift, <c>Waiting</c>).</summary>
public sealed record Waiting(string Source, string Session, string Project, string Reason, string? Request = null, double? At = null)
{
    /// <summary>What makes two waits the same request, as the Mac compares them.</summary>
    public WaitingIdentity Identity => new(Source, Session, Reason, Request ?? "unidentified");
}

/// <summary><c>[source, session, reason, request ?? "unidentified"]</c> from Sources/Companion.swift, as a value.</summary>
public readonly record struct WaitingIdentity(string Source, string Session, string Reason, string Request);

/// <summary>
/// Something that happened in a session (Sources/Companion.swift, <c>Activity</c>): <c>work</c> (with an action),
/// <c>meal</c> (with an amount), <c>done</c>, <c>reply</c>, <c>new_chat</c> or <c>new_project</c>.
/// </summary>
public sealed record Activity(string Kind, string Source, string Project, string? Action = null, long? Amount = null);

/// <summary>
/// One report from the session reader: what the Python printed as a JSON line (Sources/Companion.swift, <c>Update</c>).
/// Only labels, counts and state: never prompt or tool text.
/// </summary>
public sealed record Update(long Total, IReadOnlyList<Waiting> Waiting, IReadOnlyList<Activity> Events, bool? Busy = null)
{
    public bool Equals(Update? other) =>
        other is not null && Total == other.Total && Busy == other.Busy
        && this.Waiting.SequenceEqual(other.Waiting) && Events.SequenceEqual(other.Events);

    public override int GetHashCode() => HashCode.Combine(Total, Busy, this.Waiting.Count, Events.Count);
}
