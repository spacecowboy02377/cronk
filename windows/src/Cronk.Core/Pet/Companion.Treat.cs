using Cronk.Core.Motion;

namespace Cronk.Core.Pet;

// The berry treat: Sources/Companion.swift:88-105, 300-362 and 453-459.
public sealed partial class Companion
{
    /// <summary>How long the frame a soft cut left fades out over the new one (Sources/Companion.swift:104).</summary>
    public const double CutFade = 0.18;

    private const string Hop = "Berry_Hop", Scoop = "Berry_Scoop";
    /// <summary>Getting up or down, which a berry lets play out (Sources/Companion.swift:319).</summary>
    private static readonly HashSet<string> Rising = ["Sleep_Down", "Sleep_Up", "Sit_Down", "Stand_Up"];

    /// <summary>A berry you gave him: the cursor it comes from, kept from the menu click until the chomp is over.</summary>
    private PointD? _treatFrom;
    /// <summary>Hop and scoop take turns.</summary>
    private string _nextCatch = Hop;
    private bool _chomped;
    private BerryShot? _shot;
    private double _shotStart;
    /// <summary>When something cut him short: the frame he was in fades out over the new one.</summary>
    private double? _cutAt;

    /// <summary>The chomps so far.</summary>
    public int Catches { get; private set; }

    /// <summary>He is catching a berry you gave him, from the menu click until the chomp is over.</summary>
    public bool Feeding => _treatFrom is not null;

    /// <summary>
    /// Whether "Give Cronk a berry" does anything now. Never while his sign has something to do (a beat under way, a
    /// "done!" still due, a note to put away): the berry would cut in, and the board would pop back into his paws for
    /// its put-away after the chomp.
    /// </summary>
    public bool CanGiveBerry =>
        Waiting.Count == 0 && !Feeding && !Away && !Travelling && _pickupFrame is null && _dropping is null
        && !Clip.StartsWith("Life_Sign", StringComparison.Ordinal) && !_ladder.WantsStage(Alert);

    /// <summary>Asked when a soft cut starts: the App keeps the frame on screen to fade it out.</summary>
    public Action? OnSoftCut { get; set; }

    /// <summary>A soft cut is fading the old frame out now.</summary>
    public bool Crossfading => _cutAt is { } at && Clock - at < CutFade;

    /// <summary>How much of the cut-from frame still shows over the new one; null when none.</summary>
    public double? CutAlpha => _cutAt is { } at && Clock - at < CutFade ? 1 - Easing.Smooth((Clock - at) / CutFade) : null;

    /// <summary>
    /// The berry's arc from <paramref name="cursor"/> into his lips on the bite frame of <paramref name="name"/>
    /// (Berry_Hop or Berry_Scoop). He faces the side it comes from, unless <paramref name="facingLeft"/> keeps the
    /// side of a catch already under way.
    /// </summary>
    public BerryShot? TreatShot(PointD cursor, string name, bool? facingLeft = null)
    {
        if (Clips.GetValueOrDefault(name) is not { Bite: { } bite } info) return null;
        var picture = Picture;
        var left = facingLeft ?? cursor.X < Global(picture.Center).X;
        var target = Global(DeskMotion.Lip(info, bite, picture, left));
        return new BerryShot(BerryShot.Start(cursor, target, Scale, left), target, name, left, Scale, (double)bite / info.Fps);
    }

    /// <summary>
    /// "Give Cronk a berry", from the cursor at <paramref name="cursor"/> (desk): whatever he is doing (a routine, his
    /// book, a celebration, a nudge) is cut short with a soft cut, and he gets up if he must; waking, sitting down or
    /// standing up play out. The berry flies once he stands, and he always catches it.
    /// </summary>
    public void GiveBerry(PointD cursor)
    {
        if (!CanGiveBerry) return;
        _treatFrom = cursor; _lastActivity = Clock;
        _activity = null; _pendingRoutine = null; _wantsPeer = false; _sleepPending = false;
        WakeIfNeeded();
        if (Rising.Contains(Clip)) return;
        SoftCut(); Play(Seated ? "Stand_Up" : "Standing_Idle");
        if (Clip == "Standing_Idle") LaunchTreat(alreadyCut: true);
    }

    /// <summary>
    /// The catch starts. Turning round for a berry from behind him is a soft cut, unless he was cut from something
    /// else this very moment (that cut covers the turn).
    /// </summary>
    private void LaunchTreat(bool alreadyCut = false)
    {
        if (_treatFrom is not { } from || TreatShot(from, _nextCatch) is not { } attempt) { EndTreat(); return; }
        _nextCatch = _nextCatch == Hop ? Scoop : Hop;
        if (attempt.Mirrored != Mirrored && !alreadyCut) SoftCut();
        _shot = attempt; _shotStart = Clock; _chomped = false; Mirrored = attempt.Mirrored; _lastActivity = Clock;
        Play(attempt.Clip);
        TreatFlight();
    }

    /// <summary>
    /// He was resized, or moved by a display change, mid-treat. A berry in flight re-aims at his mouth (the same
    /// catch, side and timing); one not thrown yet is solved when he stands.
    /// </summary>
    public void RetargetTreat()
    {
        if (_shot is not { } old || _treatFrom is not { } from || TreatShot(from, old.Clip, old.Mirrored) is not { } aim) return;
        _shot = aim; TreatFlight();
    }

    /// <summary>The treat is over (chomped, or he left the screen): no berry is left behind.</summary>
    public void EndTreat()
    {
        _treatFrom = null; _shot = null; BerryDesk?.Hide(); NeedsDisplay = true;
    }

    /// <summary>Cut to something new without a pop: the frame he was in fades out over <see cref="CutFade"/> s.</summary>
    private void SoftCut()
    {
        OnSoftCut?.Invoke();
        _cutAt = Clock;
    }

    /// <summary>The berry pops in, arcs into his lips on the bite frame, then shrinks into his moving mouth.</summary>
    private void TreatFlight()
    {
        if (_shot is not { } shot || !Clips.TryGetValue(shot.Clip, out var info)) return;
        double age = Math.Max(0, Clock - _shotStart), size = BerryShot.Radius * shot.Scale;
        if (age < shot.BiteTime)
        {
            BerryDesk?.Show(shot.Point(age), size * Easing.Smooth(age / 0.1), age * 7);
            return;
        }
        if (!_chomped) { _chomped = true; Catches++; }
        var u = Easing.Unit((age - shot.BiteTime) / 0.1);
        if (u >= 1) { BerryDesk?.Hide(); return; }
        var jaw = Global(DeskMotion.Lip(info, (int)(age * 60), Picture, shot.Mirrored));
        BerryDesk?.Show(shot.Target + (jaw - shot.Target) * u, size * (1 - Easing.Smooth(u)), 0);
    }

    /// <summary>
    /// A berry you gave him comes first in chooseNext: he gets up and catches it, and only after the chomp does
    /// anything else (a request, a "done!", calm life) get its turn. True when it chose what he plays.
    /// </summary>
    private bool NextInTreat()
    {
        if (!Feeding) return false;
        if (_shot is not null) { EndTreat(); return false; }
        if (Seated) Play("Stand_Up");
        else LaunchTreat();
        return true;
    }
}
