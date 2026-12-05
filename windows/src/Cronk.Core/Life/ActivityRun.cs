namespace Cronk.Core.Life;

/// <summary>
/// One run of an activity (Sources/CalmLife.swift:136-177): the start, then middles (never the same twice
/// running) while the session, finish included, still fits in <c>length</c> seconds, then the finish. Asked at
/// each segment's end; <c>endEarly</c> (something needs him) skips straight to the finish.
/// </summary>
public sealed class ActivityRun
{
    private readonly double _length;
    private readonly IReadOnlyDictionary<string, double> _durations;
    private readonly Func<ClosedRange, double> _roll;
    private double _filled;
    private string? _last;
    private string? _ahead;          // picked as the piece before it began, so it can decode meanwhile
    private bool _finished;

    /// <param name="durations">Seconds per piece; a missing piece counts as 0.</param>
    /// <param name="roll">The dice: a value in the range. Defaults to <see cref="ClosedRange.RandomIn"/>.</param>
    public ActivityRun(ActivityFamily family, double length, IReadOnlyDictionary<string, double> durations,
        Func<ClosedRange, double>? roll = null)
    {
        ArgumentNullException.ThrowIfNull(family);
        ArgumentNullException.ThrowIfNull(durations);
        Family = family;
        _length = length;
        _durations = durations;
        _roll = roll ?? ClosedRange.RandomIn;
    }

    public ActivityFamily Family { get; }

    /// <summary>Nothing has played yet (a seat change may still come first).</summary>
    public bool Fresh => _last is null;

    /// <summary>The piece <c>Next(endEarly: false)</c> plays next: the app decodes only this one ahead.</summary>
    public string? Upcoming => _finished ? null : _last is null ? Family.Start : _ahead;

    public string? Next(bool endEarly)
    {
        if (_finished) return null;
        if (endEarly && _last is null) { _finished = true; return null; }   // never started: nothing to wind down
        var piece = endEarly ? Family.Finish : Upcoming ?? Family.Finish;
        _last = piece;
        if (piece == Family.Finish) { _finished = true; _ahead = null; return piece; }
        _filled += Duration(piece);
        _ahead = Pick(after: piece);
        return piece;
    }

    /// <summary>A middle that isn't the one just played, while it and the finish still fit; else the finish.</summary>
    private string Pick(string after)
    {
        var choices = Family.Middles.Where(m => m != after).ToArray();
        var pick = choices[Math.Min(choices.Length - 1, (int)_roll(new ClosedRange(0, choices.Length)))];
        var room = _length - _filled - Duration(Family.Finish);
        return Duration(pick) > room ? Family.Finish : pick;
    }

    private double Duration(string piece) => _durations.GetValueOrDefault(piece);
}
