namespace Cronk.Core.Life;

/// <summary>What he does next, when nothing else (an alert, a game, a carry) wants him (Sources/CalmLife.swift:31).</summary>
public enum CalmBeat { Baseline, Fidget, Moment, Activity, Nap, Sleep, Wake }

/// <summary>
/// Croco as calm company (Sources/CalmLife.swift:33-111): mostly just there, a fidget now and then, a bigger
/// moment every few minutes, naps he takes on his own, asleep when you're away. Your cursor resting on him
/// comes first: nothing starts while it's there, and it wakes him. Pure, with an injected clock and dice.
/// </summary>
public sealed class CalmLife
{
    private readonly Func<ClosedRange, double> _roll;
    private double _nextFidget, _nextMoment, _nextNap;
    private double? _napEnd;                    // set while he naps; null awake or in away-sleep
    private double _lastNear = double.NegativeInfinity;
    private int _momentsSinceActivity;

    /// <param name="now">The clock, in seconds.</param>
    /// <param name="timing">Defaults to <see cref="CalmTiming.Live"/>.</param>
    /// <param name="roll">The dice: a value in the range. Defaults to <see cref="ClosedRange.RandomIn"/>.</param>
    public CalmLife(double now, CalmTiming? timing = null, Func<ClosedRange, double>? roll = null)
    {
        Timing = timing ?? CalmTiming.Live;
        _roll = roll ?? ClosedRange.RandomIn;
        _nextFidget = now + _roll(Timing.Fidget);
        _nextMoment = now + _roll(Timing.Moment);
        _nextNap = now + _roll(Timing.NapEvery);
    }

    public CalmTiming Timing { get; private set; }

    /// <summary>The next bigger moment will be an activity: the app decodes its opening ahead.</summary>
    public bool ActivityIsNext => _momentsSinceActivity + 1 >= Timing.ActivityEvery;

    /// <summary>Called at each decision point (a clip ending, a loop turning over).</summary>
    /// <param name="inputIdle">Seconds since the last keyboard or mouse input.</param>
    public CalmBeat Next(double now, bool working, bool near, double inputIdle, bool asleep)
    {
        if (near) _lastNear = now;
        if (asleep)
        {
            var napOver = _napEnd is { } end && now >= end;
            if (near || (napOver && inputIdle < Timing.Away)) { WokeUp(now); return CalmBeat.Wake; }
            return CalmBeat.Sleep;
        }
        if (inputIdle >= Timing.Away) { _napEnd = null; return CalmBeat.Sleep; }   // away: sleeps until you come near
        if (now - _lastNear <= Timing.Settle) return CalmBeat.Baseline;            // a full settle after you leave
        if (now >= _nextNap)
        {
            _napEnd = now + _roll(Timing.NapLength);
            _nextNap = double.PositiveInfinity;                                     // set again when he wakes
            return CalmBeat.Nap;
        }
        if (now >= _nextMoment)
        {
            _nextMoment = now + _roll(working ? Timing.MomentWorking : Timing.Moment);
            Breathe(now);
            _momentsSinceActivity += 1;
            if (_momentsSinceActivity >= Timing.ActivityEvery) { _momentsSinceActivity = 0; return CalmBeat.Activity; }
            return CalmBeat.Moment;
        }
        if (now >= _nextFidget)
        {
            _nextFidget = now + _roll(Timing.Fidget);
            return CalmBeat.Fidget;
        }
        return CalmBeat.Baseline;
    }

    /// <summary>
    /// New timing, and a fresh schedule from now in it: a preview shows his day at once instead of waiting
    /// out the old one (a nap under way ends on the new clock too).
    /// </summary>
    public void Retime(CalmTiming timing, double now)
    {
        ArgumentNullException.ThrowIfNull(timing);
        Timing = timing;
        _nextFidget = now + _roll(timing.Fidget);
        _nextMoment = now + _roll(timing.Moment);
        _nextNap = now + _roll(timing.NapEvery);
        if (_napEnd is not null) _napEnd = now + _roll(timing.NapLength);
    }

    /// <summary>
    /// He woke, whatever woke him (his own nap ending, your cursor, an alert): the next nap is a fresh calm
    /// spell away, and he breathes before anything else.
    /// </summary>
    public void WokeUp(double now)
    {
        _napEnd = null;
        _nextNap = now + _roll(Timing.NapEvery);
        Breathe(now);
    }

    /// <summary>An activity he stuck with has ended (it ran up to a minute, or something needed him).</summary>
    public void Finished(double now) => Breathe(now);

    /// <summary>
    /// After a bigger beat (a moment, waking up) he breathes before anything else: no fidget right behind it,
    /// and whatever fell due meanwhile (a long nap, the PC asleep) waits a fidget's interval rather than
    /// bursting out back to back.
    /// </summary>
    private void Breathe(double now)
    {
        var floor = now + _roll(Timing.Fidget);
        _nextFidget = Math.Max(_nextFidget, floor);
        if (_nextMoment <= now) _nextMoment = floor;
    }
}
