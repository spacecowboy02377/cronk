using System.Diagnostics;

namespace Cronk.Core.Sign;

/// <summary>One beat of Croco's sign acting. Each beat plays one baked clip. Sources/SignLadder.swift:4</summary>
public enum SignBeat { Write, Show, Rest, Point, March, Done, PutAway, PutAwayGround }

/// <summary>Swift's computed properties on <c>SignBeat</c>, as C# 14 extension properties.</summary>
public static class SignBeatExtensions
{
    // Sources/SignLadder.swift:6, indexed by the beat's raw value.
    private static readonly string[] ClipNames = ["Write", "Hold", "SetDown", "Point", "March", "Done", "PutAway", "PutAwayGround"];

    extension(SignBeat beat)
    {
        public string Clip => "Life_Sign" + ClipNames[(int)beat];

        /// <summary>
        /// The beats that can follow this one, which the app preloads as it starts: each beat's sheets take up to
        /// ~0.6 s to decode (the march's), a visible freeze if they load as it plays. Two at most, the sheets the
        /// caches hold besides the one playing. Sources/SignLadder.swift:10
        /// </summary>
        public IReadOnlyList<SignBeat> Upcoming => beat switch
        {
            SignBeat.Write => [SignBeat.Show],
            SignBeat.Show => [SignBeat.Rest, SignBeat.PutAway],
            SignBeat.Rest or SignBeat.Point => [beat == SignBeat.Rest ? SignBeat.Point : SignBeat.March, SignBeat.PutAwayGround],
            SignBeat.March => [SignBeat.PutAwayGround],
            SignBeat.Done => [SignBeat.PutAway],
            _ => [],   // PutAway, PutAwayGround
        };
    }
}

/// <summary>
/// Swift's <c>AlertSummary.Kind</c>. C# can't nest a type named Kind beside the <see cref="AlertSummary.Kind"/>
/// property, so it lives here.
/// </summary>
public enum AlertKind { Approval, Question }

/// <summary>What is waiting on you, boiled down to what the sign needs. Sources/SignLadder.swift:23</summary>
public sealed record AlertSummary(AlertKind Kind, int Count, IReadOnlyList<string> Projects, double FirstSeen)
{
    /// <summary>
    /// The source ("Claude", "Codex") of each project, in the same order: the small line's fallback when a
    /// project's name has letters his handwriting doesn't have.
    /// </summary>
    public IReadOnlyList<string> Sources { get; init; } = [];

    /// <summary>Equal by value, lists included, like the Swift struct's synthesized Equatable.</summary>
    public bool Equals(AlertSummary? other) =>
        other is not null && Kind == other.Kind && Count == other.Count && FirstSeen == other.FirstSeen
        && Projects.SequenceEqual(other.Projects) && Sources.SequenceEqual(other.Sources);

    public override int GetHashCode() => HashCode.Combine(Kind, Count, Projects.Count, Sources.Count);
}

/// <summary>Seconds that shape the ladder. <see cref="Preview"/> compresses it for "Preview the sign". Sources/SignLadder.swift:35</summary>
public sealed record SignTiming
{
    public double RestAfter { get; init; } = 4.0;        // Sources/SignLadder.swift:36
    public double PointAt { get; init; } = 25.0;         // Sources/SignLadder.swift:36
    public double MarchAt { get; init; } = 75.0;         // Sources/SignLadder.swift:36
    public double PointCooldown { get; init; } = 20.0;   // Sources/SignLadder.swift:36
    public double DoneMinTurn { get; init; } = 20.0;     // Sources/SignLadder.swift:37
    public double DoneCooldown { get; init; } = 90.0;    // Sources/SignLadder.swift:37

    public static SignTiming Live { get; } = new();
    public static SignTiming Preview { get; } = new()   // Sources/SignLadder.swift:39-40
    {
        RestAfter = 2, PointAt = 9, MarchAt = 16, PointCooldown = 60, DoneMinTurn = 0, DoneCooldown = 0,
    };
}

/// <summary>
/// Croco can't talk, so he writes. The ladder decides the next sign beat whenever a clip ends: write to himself →
/// show you → set it at his feet → jab at it there (25 s) → protest march (75 s), which ends with him throwing it
/// down flat at his feet, where it lies until you answer: he marches once per alert. A pat means "I've seen it":
/// he calms down and the board waits at his feet until you answer. Sources/SignLadder.swift:48
/// A class rather than Swift's struct: the app keeps one ladder and only ever mutates it in place.
/// </summary>
public sealed class SignLadder
{
    private enum Phase { Idle, Writing, Showing, Resting, AfterDone }

    private Phase phase = Phase.Idle;
    private double? runStart;
    private double showSince = double.NegativeInfinity, lastPoint = double.NegativeInfinity;
    private bool marched;
    private double lastDone = double.NegativeInfinity;
    private bool calm, pendingDone, interrupted, restart;
    /// <summary>The note was at his feet when he was picked up: it reappears there as it was when he lands.</summary>
    private bool carriedAtFeet;

    public SignTiming Timing { get; set; } = SignTiming.Live;
    public bool BoardAtFeet { get; private set; }

    /// <summary>
    /// The beat whose last frame is the note at his feet: leaning where SetDown left it, or lying flat where the
    /// march threw it.
    /// </summary>
    public SignBeat RestingBoard { get; private set; } = SignBeat.Rest;

    /// <summary>True while the sign has something to do, so the pet should stand and listen to the ladder.</summary>
    public bool WantsStage(AlertSummary? alert) =>
        alert is not null || runStart is not null || pendingDone || phase == Phase.AfterDone;

    public SignBeat? Next(double now, AlertSummary? alert, bool quiet, bool carried)
    {
        if (carried)
        {
            // The note stays where it was (the app draws nothing of it while he dangles); on landing it is back
            // at his feet as it was, or, if it was in his paws, he sets it down again.
            if (runStart is not null && !interrupted) { interrupted = true; carriedAtFeet = BoardAtFeet; }
            return null;
        }
        if (alert is null) return Settle();
        if (restart) { restart = false; runStart = null; }
        if (runStart is not { } start)
        {
            runStart = now; phase = Phase.Writing; BoardAtFeet = false; calm = false; interrupted = false;
            lastPoint = double.NegativeInfinity; marched = false; RestingBoard = SignBeat.Rest; pendingDone = false;
            return SignBeat.Write;
        }
        if (interrupted)
        {
            interrupted = false;
            if (carriedAtFeet) return null;
            return Rest();
        }
        // Escalation counts from when this run began, so an alert that was already old at launch still starts
        // with writing instead of jumping to the march.
        var age = now - Math.Max(alert.FirstSeen, start);
        switch (phase)
        {
            case Phase.Idle or Phase.AfterDone or Phase.Writing:
                phase = Phase.Showing; showSince = now;
                return SignBeat.Show;
            case Phase.Showing:
                return (calm || now - showSince >= Timing.RestAfter) ? Rest() : SignBeat.Show;
            case Phase.Resting:
                if (calm || quiet) return null;
                if (age >= Timing.MarchAt && !marched)
                {
                    // He marches with it and throws it down flat at his feet: nothing to set down after, and it
                    // lies there until you answer.
                    marched = true; RestingBoard = SignBeat.March;
                    return SignBeat.March;
                }
                if (age >= Timing.PointAt && age < Timing.MarchAt && now - lastPoint >= Timing.PointCooldown)
                {
                    // He jabs the note where it rests: it stays at his feet, nothing to set down after.
                    lastPoint = now;
                    return SignBeat.Point;
                }
                return null;
        }
        throw new UnreachableException();
    }

    /// <summary>
    /// A new request arrived mid-run: the run restarts at its next beat, so he writes and shows a note for
    /// everything now waiting, and a pat's calm or the one march don't silence it.
    /// </summary>
    public void NewRequest()
    {
        if (runStart is not null) restart = true;
    }

    /// <summary>
    /// He was sent away: the run ends and the note goes with him. A request still waiting when he comes back
    /// starts a fresh run.
    /// </summary>
    public void EndRun()
    {
        runStart = null; phase = Phase.Idle; BoardAtFeet = false; RestingBoard = SignBeat.Rest;
        calm = false; interrupted = false; carriedAtFeet = false; restart = false; pendingDone = false;
    }

    /// <summary>A pat during an alert: no more escalation for this run.</summary>
    public void Patted(double now)
    {
        if (runStart is not null) calm = true;
    }

    /// <summary>A turn finished with nothing waiting: a long enough one earns a proud "done!".</summary>
    public void Finished(double now, double turnLength)
    {
        if (!(runStart is null && turnLength >= Timing.DoneMinTurn && now - lastDone >= Timing.DoneCooldown)) return;
        pendingDone = true; lastDone = now;
    }

    private SignBeat Rest()
    {
        phase = Phase.Resting; BoardAtFeet = true; RestingBoard = SignBeat.Rest;
        return SignBeat.Rest;
    }

    /// <summary>Nothing is waiting: tidy up the board, or show a finished turn.</summary>
    private SignBeat? Settle()
    {
        if (runStart is not null)
        {
            // In his paws he tucks it behind his back; waiting at his feet, it poofs away there. Answered while he
            // was carried, there is no note to tidy: it went when he was lifted.
            bool atFeet = BoardAtFeet, carried = interrupted;
            runStart = null; calm = false; interrupted = false; carriedAtFeet = false; BoardAtFeet = false;
            phase = Phase.Idle;
            if (!carried) return atFeet ? SignBeat.PutAwayGround : SignBeat.PutAway;
        }
        if (pendingDone)
        {
            pendingDone = false; phase = Phase.AfterDone;
            return SignBeat.Done;
        }
        if (phase == Phase.AfterDone)
        {
            phase = Phase.Idle;
            return SignBeat.PutAway;
        }
        return null;
    }
}
