using Cronk.Core.Life;
using Cronk.Core.Sessions;
using Cronk.Core.Sign;

namespace Cronk.Core.Pet;

// Sessions and the sign: Sources/Companion.swift:205-272 and 364-414.
public sealed partial class Companion
{
    private static readonly string[] PartyKinds = ["new_project", "new_chat", "reply"];
    private static readonly Dictionary<string, int> PartyPriority = new() { ["reply"] = 0, ["new_chat"] = 1, ["new_project"] = 2 };

    private bool _busy;
    private double _lastActivity;
    private Dictionary<WaitingIdentity, double> _observedAt = new();
    private readonly SignLadder _ladder = new();
    private readonly VariantPicker _picker;
    private string? _runMessage;
    private string? _doneProject, _doneSource;
    /// <summary>When each project's current turn began, keyed by source and project: a long turn in one project must not make another's short turn earn "done!".</summary>
    private readonly Dictionary<string, double> _workStarted = new(StringComparer.Ordinal);
    private AlertSummary? _previewAlert;
    private double _previewEnds;
    private double? _calmPreviewEnds;
    private Activity? _celebration;
    private double _workUntil;

    /// <summary>Tokens he has eaten, as the reader counts them.</summary>
    public long Total { get; private set; }

    /// <summary>What is waiting on you.</summary>
    public IReadOnlyList<Waiting> Waiting { get; private set; } = [];

    /// <summary>"Quiet for an hour": the sign stops at the board on the floor until this time.</summary>
    public double QuietUntil { get; private set; }

    public bool IsQuiet => Clock < QuietUntil;

    /// <summary>What Croco has written on his board. The sign ladder sets it per alert.</summary>
    public SignMessage SignMessage { get; private set; } = new("need ur OK!", "tamagocode", 1);

    public void ToggleQuiet() => QuietUntil = IsQuiet ? 0 : Clock + 3600;

    /// <summary>What is waiting on you, for the sign. "Preview the sign" stands in a practice alert.</summary>
    private AlertSummary? Alert
    {
        get
        {
            if (_previewAlert is not null) return _previewAlert;
            if (Waiting.Count == 0) return null;
            var projects = new List<string>();
            var sources = new List<string>();
            foreach (var w in Waiting)
            {
                var name = w.Project.Length == 0 ? w.Source : w.Project;
                if (projects.Contains(name)) continue;
                projects.Add(name); sources.Add(w.Source);
            }
            var kind = Waiting.Any(w => w.Reason == "approval") ? AlertKind.Approval : AlertKind.Question;
            var firstSeen = _observedAt.Count > 0 ? _observedAt.Values.Min() : Clock;
            return new AlertSummary(kind, Waiting.Count, projects, firstSeen) { Sources = sources };
        }
    }

    /// <summary>A new snapshot from the session reader (Sources/Companion.swift:364-412).</summary>
    public void Update(Update value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var before = Waiting.Select(w => w.Identity).ToHashSet();
        var after = value.Waiting.Select(w => w.Identity).ToHashSet();
        Waiting = value.Waiting;
        Total = value.Total;
        var fresh = after.Except(before).ToHashSet();
        _busy = value.Busy ?? _busy;
        if (value.Events.Count > 0 || fresh.Count > 0 || _busy || !before.SetEquals(after)) _lastActivity = Clock;
        _observedAt = _observedAt.Where(o => after.Contains(o.Key)).ToDictionary(o => o.Key, o => o.Value);
        foreach (var w in Waiting.Where(w => !_observedAt.ContainsKey(w.Identity)))
            _observedAt[w.Identity] = Clock - Math.Max(0, w.At is { } at ? _unixNow() - at : 0);
        if (fresh.Count > 0) NewRequest();
        if (Away || Travelling) return;
        if (Waiting.Count == 0 && before.Count > 0) _runMessage = null;
        var party = Party(value.Events);
        TimeTurns(value.Events);
        // Only something that needs him wakes him: a request, a celebration, a done turn.
        if (Waiting.Count > 0 || party is not null || _ladder.WantsStage(null)) WakeIfNeeded();
        // Answered while he waits beside his board: tidy it away now. A sign beat in his paws finishes first,
        // so the board never vanishes mid-gesture.
        var answered = before.Count > 0 && Waiting.Count == 0 && Clip == "Standing_Idle";
        var doneWaiting = _ladder.WantsStage(null) && CanInterruptForCompany;
        var interrupt = (CanInterruptForCompany || Clip == "Pat_Lean") && (fresh.Count > 0 || party is not null);
        if (_pickupFrame is null && _dropping is null && !Feeding && (answered || interrupt || doneWaiting)) ChooseNext();
    }

    private void NewRequest()
    {
        _attention.WantsPat = false;
        OnNewAlert?.Invoke();   // a berry he's catching finishes first
        _ladder.NewRequest(); _runMessage = null;   // a new note for everything now waiting
        // A real request ends a practice one, so the run restarts with its words, not the preview's.
        if (_previewAlert is not null) { _previewAlert = null; _ladder.Timing = SignTiming.Live; }
        _art.PrepareRoutine("Life_SignWrite");      // the first beat decodes while he stands up, not at frame 0
    }

    /// <summary>The celebration this update brings, kept if it outranks the one already waiting.</summary>
    private Activity? Party(IReadOnlyList<Activity> events)
    {
        var party = PartyKinds.Select(kind => events.LastOrDefault(e => e.Kind == kind)).FirstOrDefault(e => e is not null);
        if (party is not null && Waiting.Count == 0 &&
            PartyPriority.GetValueOrDefault(party.Kind) >= PartyPriority.GetValueOrDefault(_celebration?.Kind ?? ""))
            _celebration = party;
        return party;
    }

    /// <summary>Each project's turn is timed on its own: its "done" is judged by its own start.</summary>
    private void TimeTurns(IReadOnlyList<Activity> events)
    {
        foreach (var e in events.Where(e => e.Kind is "work" or "done"))
        {
            var turn = e.Source + "\n" + e.Project;
            _workUntil = e.Kind == "done" ? 0 : Clock + 18;
            if (e.Kind == "work") { _workStarted.TryAdd(turn, Clock); continue; }
            if (_workStarted.TryGetValue(turn, out var began))
            {
                _ladder.Finished(Clock, Clock - began);
                if (Waiting.Count == 0 && _ladder.WantsStage(null)) _art.PrepareRoutine("Life_SignDone");   // decoded before it plays
            }
            _doneProject = e.Project.Length == 0 ? e.Source : e.Project;
            _doneSource = e.Source;
            _workStarted.Remove(turn);
        }
    }

    /// <summary>
    /// Runs the ladder against a practice alert at preview speed, then clears it. <paramref name="project"/> names the
    /// note's project line (the launch video signs "my-app").
    /// </summary>
    public void PreviewSign(string project = "tamagocode")
    {
        if (Away || Travelling || _pickupFrame is not null || _dropping is not null || Feeding || Waiting.Count > 0) return;
        _previewAlert = new AlertSummary(AlertKind.Approval, 1, [project], Clock);
        _previewEnds = Clock + 26;
        _ladder.Timing = SignTiming.Preview;
        _lastActivity = Clock; WakeIfNeeded();
        if (CanInterruptForCompany || Clip.StartsWith("Life_", StringComparison.Ordinal)) ChooseNext();
    }

    /// <summary>"Preview calm life": his day at six times speed for 3 minutes, then live again.</summary>
    public void PreviewCalm()
    {
        _calmPreviewEnds = Clock + 180;
        Calm.Retime(CalmTiming.Preview, Clock);
    }

    private void StartSign(SignBeat beat, AlertSummary? alert)
    {
        if (beat is SignBeat.PutAway or SignBeat.PutAwayGround)
        {
            // He tidies away the note you saw: the same words, in the same hand.
            Play(SignClip(beat));
            return;
        }
        if (beat == SignBeat.Write && alert is not null) _runMessage = SignMessages.Main(alert, _picker);
        string main;
        string? sub, fallback;
        if (beat == SignBeat.Done)
        {
            main = SignMessages.Finished(_picker); sub = _doneProject; fallback = _doneSource;
        }
        else
        {
            main = _runMessage ?? SignMessages.Approval[0];
            sub = (alert is null ? null : SignMessages.Project(alert, Clock)) ?? SignMessage.Sub;
            fallback = (alert is null ? null : SignMessages.Source(alert, Clock)) ?? SignMessage.SubFallback;
        }
        // One seed per message, so its handwriting doesn't re-wobble between beats while it is shown.
        SignMessage = new SignMessage(main, sub, SignMessage.SeedFor(main), fallback);
        if (beat != SignBeat.Done && _runMessage is not null) _runMessage = SignMessages.Run(beat, main);
        Play(SignClip(beat));
        foreach (var next in beat.Upcoming) _art.PrepareRoutine(SignClip(next));   // decoded before they play
    }

    /// <summary>A beat whose clip is not baked yet falls back to one that is, so the ladder keeps moving.</summary>
    private string SignClip(SignBeat beat)
    {
        if (Clips.ContainsKey(beat.Clip)) return beat.Clip;
        var held = SignBeat.Show.Clip;
        return beat switch
        {
            SignBeat.Rest or SignBeat.PutAway or SignBeat.PutAwayGround => "Standing_Idle",
            _ => Clips.ContainsKey(held) ? held : "Standing_Idle",
        };
    }

    private void WakeIfNeeded()
    {
        if (Clip == "Sleep_Back" && _pickupFrame is null && _dropping is null) WakeUp();
    }

    private void WakeUp() { Calm.WokeUp(Clock); Play("Sleep_Up"); }
}
