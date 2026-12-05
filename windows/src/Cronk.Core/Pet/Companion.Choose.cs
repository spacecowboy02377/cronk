using Cronk.Core.Life;
using Cronk.Core.Motion;
using Cronk.Core.Sign;

namespace Cronk.Core.Pet;

// What he does next: Sources/Companion.swift:265-299 and 415-546.
public sealed partial class Companion
{
    private static readonly HashSet<string> CompanyClips = ["Desk_Idle", "Desk_Peer", "Seated_Belly_Pat", "Standing_Idle"];
    private static readonly HashSet<string> SeatedClips = ["Desk_Idle", "Desk_Peer", "Pat_Lean", "Sit_Down", "Sleep_Up", "Berry_Tantrum", DeskDrop.Clip];

    private DeskAttention _attention = new();
    private string? _pendingRoutine;
    /// <summary>Picked ahead so their sheets decode before they play.</summary>
    private string? _nextFidget, _nextMoment;
    private bool _wantsPeer, _sleepPending;
    /// <summary>The activity under way: its segments play one after another until it winds down through its finish.</summary>
    private ActivityRun? _activity;
    private string? _lastFamily;
    /// <summary>Picked once calm life says the next bigger moment is an activity, so its opening decodes ahead.</summary>
    private ActivityFamily? _nextFamily;

    private bool CanInterruptForCompany => CompanyClips.Contains(Clip);

    private bool Seated =>
        _repertoire.Routines.GetValueOrDefault(Clip)?.Seated ?? Clips.GetValueOrDefault(Clip)?.Routine?.Seated ?? SeatedClips.Contains(Clip);

    /// <summary>A click on him: every pat lands visibly (a squish), and calms the sign or gets him to lean in.</summary>
    public void Pat()
    {
        _squishedAt = Clock; NeedsDisplay = true;
        _lastActivity = Clock; WakeIfNeeded();
        if (Alert is not null) { _ladder.Patted(Clock); _attention.Touch(); return; }
        if (Travelling || Away || Feeding) return;
        _attention.Touch();
        if (CanInterruptForCompany) ChooseNext();
    }

    /// <summary>
    /// Your cursor resting on him gets noticed, even while a session works (you came to him): seated he peers at
    /// once; standing he sits first; asleep he wakes; mid-routine he peers when it ends.
    /// </summary>
    public void NoticePointer(bool onFur, bool nearby, double time)
    {
        var look = _attention.Visit(onFur, nearby, time);
        if (!look || Waiting.Count > 0 || Feeding || _celebration is not null || Travelling || Away ||
            _pickupFrame is not null || _dropping is not null) return;
        _lastActivity = time;
        switch (Clip)
        {
            case "Desk_Idle": Play("Desk_Peer"); break;
            case "Sleep_Back" or "Sleep_Down": _wantsPeer = true; WakeUp(); break;
            case "Standing_Idle": _wantsPeer = true; Play("Sit_Down"); break;
            default: _wantsPeer = true; break;
        }
    }

    /// <summary>Keeps a looping clip in step with the clock, or starts it.</summary>
    private void Loop(string name)
    {
        if (Clip == name && Clips.TryGetValue(name, out var info))
        {
            var duration = (double)info.Frames / info.Fps;
            var elapsed = Math.Max(0, Clock - _started);
            _started += Math.Floor(elapsed / duration) * duration;
            FrameNumber = Math.Min(info.Frames - 1, (int)((Clock - _started) * info.Fps)); RefreshFrame();
        }
        else Play(name);
    }

    private void ChooseNext()
    {
        bool working = _busy || Clock < _workUntil, near = _attention.Resting(Clock);
        if (Clip is "Sleep_Down" or "Sleep_Back") { StayAsleep(working, near); return; }
        if (_activity is not null && ContinueActivity(near)) return;
        if (NextInTreat()) return;
        var alert = Alert;
        if (_ladder.WantsStage(alert))
        {
            if (Seated) { Play("Stand_Up"); return; }
            if (Clip is "Life_SignSetDown" or "Life_SignMarch") _restPlacement = (Picture, Mirrored);
            if (_ladder.Next(Clock, alert, IsQuiet, carried: false) is { } beat) { StartSign(beat, alert); return; }
            if (alert is not null) { Loop("Standing_Idle"); return; }
        }
        if (_celebration is { } e)
        {
            if (Seated) { Play("Stand_Up"); return; }
            _celebration = null;
            Play(e.Kind == "reply" ? "Reply_Hop" : "New_Chat");
            return;
        }
        if (_attention.WantsPat) { if (!Seated) { Play("Sit_Down"); return; } _attention.WantsPat = false; Play("Pat_Lean"); return; }
        if (_wantsPeer) { if (!Seated) { Play("Sit_Down"); return; } _wantsPeer = false; Play("Desk_Peer"); return; }
        if (_sleepPending) { if (!Seated) { Play("Sit_Down"); return; } _sleepPending = false; Play("Sleep_Down"); return; }
        CalmLife(working, near);
    }

    /// <summary>
    /// Asleep he stays asleep until something needs him or calm life wakes him (your cursor, or his nap is over).
    /// </summary>
    private void StayAsleep(bool working, bool near)
    {
        var needed = _ladder.WantsStage(Alert) || Feeding || _celebration is not null || _attention.WantsPat || _wantsPeer;
        if (needed) { WakeUp(); return; }
        if (Calm.Next(Clock, working, near, InputIdle(), asleep: true) == CalmBeat.Wake) Play("Sleep_Up");
        else Loop("Sleep_Back");
    }

    /// <summary>He finishes what he's doing: anything that needs him ends it early, through its finish. True when a piece plays.</summary>
    private bool ContinueActivity(bool near)
    {
        var run = _activity!;
        var wanted = near || _ladder.WantsStage(Alert) || _attention.WantsPat || _wantsPeer || Feeding || _celebration is not null;
        if (run.Fresh && !wanted && run.Family.Seated != Seated) { Play(run.Family.Seated ? "Sit_Down" : "Stand_Up"); return true; }
        if (run.Next(endEarly: wanted) is { } segment)
        {
            Play(segment);
            if (run.Upcoming is { } next) _art.PrepareRoutine(next);   // decodes while this piece plays
            return true;
        }
        _activity = null; Calm.Finished(Clock);   // he breathes before anything else
        return false;
    }

    /// <summary>
    /// What he does when nothing else wants him: mostly his calm baseline, a fidget now and then, a bigger moment
    /// every few minutes, a nap. The next fidget and moment are picked ahead, so their sheets decode before they play.
    /// </summary>
    private void CalmLife(bool working, bool near)
    {
        _nextFidget ??= _repertoire.Next(working, Seated, CalmGroup.Fidget);
        _nextMoment ??= _repertoire.Next(working, Seated, CalmGroup.Moment);
        // When the next bigger moment is an activity, its opening takes the moment's place in the two decoded
        // sheets the art keeps (preloading a whole family pushed these out and stalled the start).
        if (Calm.ActivityIsNext && _nextFamily is null) _nextFamily = PickFamily();
        var bigger = Calm.ActivityIsNext ? _nextFamily?.Start ?? _nextMoment : _nextMoment;
        foreach (var name in new[] { _nextFidget, bigger }) if (name is not null) _art.PrepareRoutine(name);
        if (_pendingRoutine is null && PickBeat(working, near)) return;
        if (!near && _pendingRoutine is { } pending && _repertoire.Routines.TryGetValue(pending, out var routine) && Clips.ContainsKey(pending))
        {
            if (routine.Seated != Seated) { Play(routine.Seated ? "Sit_Down" : "Stand_Up"); return; }
            _pendingRoutine = null; _repertoire.Started(pending);
            // A pick made while this one waited (a seat change first) may be this very routine.
            if (_nextFidget == pending) _nextFidget = null;
            if (_nextMoment == pending) _nextMoment = null;
            Play(pending);
            return;
        }
        Loop(Seated ? "Desk_Idle" : "Standing_Idle");
    }

    /// <summary>Asks calm life for the next beat; true when it started something (an activity, a nap) itself.</summary>
    private bool PickBeat(bool working, bool near)
    {
        switch (Calm.Next(Clock, working, near, InputIdle(), asleep: false))
        {
            case CalmBeat.Fidget: _pendingRoutine = _nextFidget; _nextFidget = null; break;
            case CalmBeat.Activity:
                // An activity he sticks with, never the same one twice running (a plain moment until one is baked).
                if ((_nextFamily ?? PickFamily()) is { } family)
                {
                    _nextFamily = null; _lastFamily = family.Name; StartActivity(family); return true;
                }
                _pendingRoutine = _nextMoment; _nextMoment = null;
                break;
            case CalmBeat.Moment: _pendingRoutine = _nextMoment; _nextMoment = null; break;
            case CalmBeat.Nap or CalmBeat.Sleep:
                if (Seated) Play("Sleep_Down"); else { _sleepPending = true; Play("Sit_Down"); }
                return true;
        }
        return false;
    }

    private ActivityFamily? PickFamily()
    {
        var others = _activities.Where(f => f.Name != _lastFamily).ToList();
        return others.Count > 0 ? others[_random.Next(others.Count)] : _activities.FirstOrDefault();
    }

    private void StartActivity(ActivityFamily family, double? length = null, bool begin = true)
    {
        var durations = new[] { family.Start }.Concat(family.Middles).Append(family.Finish)
            .Where(Clips.ContainsKey).Distinct()
            .ToDictionary(name => name, name => (double)Clips[name].Frames / Clips[name].Fps, StringComparer.Ordinal);
        var run = new ActivityRun(family, length ?? Roll(Calm.Timing.Activity), durations, Roll);
        if (run.Upcoming is { } first) _art.PrepareRoutine(first);   // a no-op when calm life decoded it ahead
        _activity = run;
        if (begin) ChooseNext();
    }

    /// <summary>
    /// "Preview reading": a session of that activity now, as calm life starts one (a routine under way finishes
    /// first). <paramref name="length"/> pins the session for the checks.
    /// </summary>
    public void PreviewActivity(string name, double? length = null)
    {
        if (_activities.FirstOrDefault(f => f.Name == name) is not { } family || Waiting.Count > 0 || Feeding || Away ||
            Travelling || _pickupFrame is not null || _dropping is not null || _activity is not null) return;
        _lastActivity = Clock; WakeIfNeeded(); _pendingRoutine = null;
        StartActivity(family, length, begin: CanInterruptForCompany);
    }

    /// <summary>The note waiting at his feet (leaning, or flat after the march) and where it is drawn, if any.</summary>
    public (SignBeat Beat, RectD Rect)? NoteAtFeet =>
        _ladder.BoardAtFeet && _restPlacement is { } place ? (_ladder.RestingBoard, place.Rect) : null;
}
