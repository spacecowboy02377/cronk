using Cronk.Core.Sign;

namespace Cronk.Core.Tests.Sign;

/// <summary>tests/sign/main.swift:150-335: the sign ladder.</summary>
public class SignLadderTests
{
    private static AlertSummary Alert(double firstSeen, int count = 1) =>
        new(AlertKind.Approval, count, ["tamagocode"], firstSeen);

    private static List<(double T, SignBeat Beat)> WalkLadder(SignLadder l, double end, bool quiet = false)
    {
        var beats = new List<(double, SignBeat)>();
        var t = 0.0;
        while (t <= end)
        {
            if (l.Next(now: t, alert: Alert(0), quiet: quiet, carried: false) is { } b) beats.Add((t, b));
            t += 1;
        }
        return beats;
    }

    [Fact] public void BeatsPreloadWhatCanFollow()
    {
        // Each sign beat loads its body and note sheets as it starts; the march's take ~0.6 s, a
        // visible freeze. So each beat names the beats that can follow it, and the app preloads them.
        Assert.Equal([SignBeat.Show], SignBeat.Write.Upcoming);
        Assert.Equal([SignBeat.Rest, SignBeat.PutAway], SignBeat.Show.Upcoming);
        Assert.Equal([SignBeat.Point, SignBeat.PutAwayGround], SignBeat.Rest.Upcoming);
        Assert.Equal([SignBeat.March, SignBeat.PutAwayGround], SignBeat.Point.Upcoming);
        Assert.Equal([SignBeat.PutAwayGround], SignBeat.March.Upcoming);
        Assert.Equal([SignBeat.PutAway], SignBeat.Done.Upcoming);
        Assert.True(SignBeat.PutAway.Upcoming.Count == 0 && SignBeat.PutAwayGround.Upcoming.Count == 0, "the last beats");
        foreach (var beat in new[] { SignBeat.Write, SignBeat.Show, SignBeat.Rest, SignBeat.Point, SignBeat.March, SignBeat.Done })
            Assert.True(beat.Upcoming.Count <= 2, "two sheets cached at most");
    }

    [Fact] public void EachBeatPlaysItsClip()
    {
        Assert.Equal(
            ["Life_SignWrite", "Life_SignHold", "Life_SignSetDown", "Life_SignPoint", "Life_SignMarch", "Life_SignDone",
             "Life_SignPutAway", "Life_SignPutAwayGround"],
            Enum.GetValues<SignBeat>().Select(b => b.Clip));
    }

    [Fact] public void LadderOpensWithWriteThenShow()
    {
        var l = new SignLadder();
        Assert.True(l.Next(now: 0, alert: Alert(0), quiet: false, carried: false) == SignBeat.Write, "opens by writing");
        Assert.True(l.Next(now: 5, alert: Alert(0), quiet: false, carried: false) == SignBeat.Show, "then shows");
    }

    [Fact] public void LadderRestsAfterShow()
    {
        var l = new SignLadder();
        l.Next(now: 0, alert: Alert(0), quiet: false, carried: false);
        l.Next(now: 5, alert: Alert(0), quiet: false, carried: false);
        Assert.True(l.Next(now: 7.5, alert: Alert(0), quiet: false, carried: false) == SignBeat.Show, "keeps showing before 4 s");
        Assert.True(l.Next(now: 9, alert: Alert(0), quiet: false, carried: false) == SignBeat.Rest, "sets it down after 4 s");
        Assert.True(l.BoardAtFeet, "the board waits at his feet");
        Assert.True(l.Next(now: 12, alert: Alert(0), quiet: false, carried: false) is null, "then waits quietly");
    }

    [Fact] public void LadderPointsAt25()
    {
        var l = new SignLadder();
        var beats = WalkLadder(l, 130);
        var points = beats.Where(b => b.Beat == SignBeat.Point).Select(b => b.T).ToList();
        var marches = beats.Where(b => b.Beat == SignBeat.March).Select(b => b.T).ToList();
        Assert.True(points.Count > 0 && points[0] is >= 25 and <= 26, "first point at 25 s");
        Assert.True(points.All(t => t < 75), "no pointing once he marches");
        Assert.True(marches.Count > 0 && marches[0] is >= 75 and <= 76, "marches at 75 s");
        Assert.True(marches.Count == 1, "marches once: the note then lies flat until you answer");
    }

    [Fact] public void PointLeavesTheBoardAtHisFeet()
    {
        // He jabs the note where it rests, so nothing sets it down again afterwards.
        var l = new SignLadder();
        var beats = WalkLadder(l, 60);
        var point = beats.Where(b => b.Beat == SignBeat.Point).Select(b => (double?)b.T).FirstOrDefault();
        Assert.True(point is not null, "he points");
        Assert.True(!beats.Any(b => b.T > point && b.Beat == SignBeat.Rest), "no set-down after pointing");
        Assert.True(l.BoardAtFeet, "the board stays at his feet while he points");
    }

    [Fact] public void MarchLeavesTheBoardAtHisFeet()
    {
        // He finishes the march by throwing the note down flat at his feet: nothing sets it down after,
        // and it lies there, flat, until you answer, so he marches once per alert.
        var l = new SignLadder();
        var beats = new List<(double T, SignBeat Beat)>();
        for (var t = 0.0; t <= 400.0; t += 1.0)
        {
            if (l.Next(now: t, alert: Alert(0), quiet: false, carried: false) is { } b) beats.Add((t, b));
            if (t == 70) Assert.True(l.RestingBoard == SignBeat.Rest, "the note leans where SetDown left it before the march");
        }
        var march = beats.Where(b => b.Beat == SignBeat.March).Select(b => (double?)b.T).FirstOrDefault();
        Assert.True(march is not null, "he marches");
        Assert.True(!beats.Any(b => b.T > march && b.Beat == SignBeat.Rest), "no set-down after the march");
        Assert.True(beats.Count(b => b.Beat == SignBeat.March) == 1, "one march per alert");
        Assert.True(l.BoardAtFeet && l.RestingBoard == SignBeat.March, "the note lies flat where the march threw it");
    }

    [Fact] public void PatStopsEscalation()
    {
        var l = new SignLadder();
        WalkLadder(l, 30);
        l.Patted(now: 30);
        var later = WalkLadder(l, 200).Where(b => b.T > 30).ToList();
        Assert.True(!later.Any(b => b.Beat is SignBeat.Point or SignBeat.March), "calm after a pat");
        Assert.True(l.BoardAtFeet, "board stays at his feet");
    }

    [Fact] public void NewRequestRestartsTheRun()
    {
        // Review: a second request mid-run went unannounced; a pat's calm and the one march outlived the
        // request they belonged to. A new request restarts the run: he writes and shows a new note.
        var l = new SignLadder();
        WalkLadder(l, 30); l.Patted(now: 30);
        l.NewRequest();
        Assert.True(l.Next(now: 31, alert: Alert(0, count: 2), quiet: false, carried: false) == SignBeat.Write, "patted: a new request writes a new note");
        var m = new SignLadder();
        WalkLadder(m, 90);
        m.NewRequest();
        Assert.True(m.Next(now: 91, alert: Alert(0, count: 2), quiet: false, carried: false) == SignBeat.Write, "marched: a new request writes a new note");
        var beats = new List<SignBeat>();
        for (var t = 92.0; t <= 200; t += 1)
            if (m.Next(now: t, alert: Alert(91, count: 2), quiet: false, carried: false) is { } b) beats.Add(b);
        Assert.True(beats.Contains(SignBeat.Point) && beats.Contains(SignBeat.March), "the new run escalates again");
    }

    [Fact] public void HidingEndsTheRun()
    {
        // Review: dismissed mid-alert, he came back beside the old note. Hiding ends the run.
        var l = new SignLadder();
        WalkLadder(l, 30); Assert.True(l.BoardAtFeet, "board at his feet");
        l.EndRun();
        Assert.True(!l.BoardAtFeet && !l.WantsStage(alert: null), "no note left, nothing to tidy");
        Assert.True(l.Next(now: 40, alert: Alert(35), quiet: false, carried: false) == SignBeat.Write, "back with a request: a fresh run");
    }

    [Fact] public void QuietCapsAtRest()
    {
        var l = new SignLadder();
        var beats = WalkLadder(l, 120, quiet: true);
        Assert.True(beats.Any(b => b.Beat == SignBeat.Rest) && !beats.Any(b => b.Beat is SignBeat.March or SignBeat.Point),
            "quiet stops at the board on the floor");
    }

    [Fact] public void LadderClearsIntoPutAway()
    {
        // Answered while the note waits at his feet (here, flat after the march): it poofs away there.
        var l = new SignLadder();
        WalkLadder(l, 76);
        Assert.True(l.Next(now: 90, alert: null, quiet: false, carried: false) == SignBeat.PutAwayGround, "answered: poof the note at his feet");
        Assert.True(l.Next(now: 92, alert: null, quiet: false, carried: false) is null, "then back to normal");
        Assert.True(!l.BoardAtFeet, "no board left behind");
    }

    [Fact] public void LadderPutsAwayTheNoteInHand()
    {
        // Answered while he still holds it up (writing or showing): he tucks it behind his back.
        var l = new SignLadder();
        WalkLadder(l, 2);
        Assert.True(!l.BoardAtFeet, "he holds it up");
        Assert.True(l.Next(now: 3, alert: null, quiet: false, carried: false) == SignBeat.PutAway, "answered: tuck it away");
    }

    [Fact] public void LadderPausesWhileCarried()
    {
        // Carried while he holds the note (showing it): nothing while he dangles, and on landing he sets it down.
        var l = new SignLadder();
        WalkLadder(l, 3);
        Assert.True(!l.BoardAtFeet, "he is holding it");
        Assert.True(l.Next(now: 4, alert: Alert(0), quiet: false, carried: true) is null, "no sign while he dangles");
        Assert.True(l.Next(now: 6, alert: Alert(0), quiet: false, carried: true) is null, "still none");
        Assert.True(l.Next(now: 12, alert: Alert(0), quiet: false, carried: false) == SignBeat.Rest, "lands and sets the board down");
        Assert.True(l.BoardAtFeet && l.RestingBoard == SignBeat.Rest, "the note is at his feet");
    }

    [Fact] public void LadderCarryKeepsTheNoteAtHisFeet()
    {
        // Review: after a pick-up, the note at his feet was set down again (SetDown replayed, the flat march
        // note turned into the leaning one). It reappears exactly as it was, with no SetDown replay.
        var l = new SignLadder();
        WalkLadder(l, 8);
        Assert.True(l.BoardAtFeet && l.RestingBoard == SignBeat.Rest, "leaning at his feet");
        Assert.True(l.Next(now: 9, alert: Alert(0), quiet: false, carried: true) is null, "no sign while he dangles");
        Assert.True(l.Next(now: 12, alert: Alert(0), quiet: false, carried: false) is null, "landing replays no set-down");
        Assert.True(l.BoardAtFeet && l.RestingBoard == SignBeat.Rest, "the note is back, leaning as it was");
        var later = new List<SignBeat>();
        for (var t = 13.0; t <= 130; t += 1)
            if (l.Next(now: t, alert: Alert(0), quiet: false, carried: false) is { } b) later.Add(b);
        Assert.True(!later.Contains(SignBeat.Rest) && !later.Contains(SignBeat.Write), "no set-down or new note after");
        Assert.True(later.Contains(SignBeat.Point) && later.Contains(SignBeat.March), "escalation goes on");
        // The note that lay flat after the march stays flat.
        var m = new SignLadder();
        WalkLadder(m, 90);
        Assert.True(m.RestingBoard == SignBeat.March && m.BoardAtFeet, "flat at his feet");
        m.Next(now: 91, alert: Alert(0), quiet: false, carried: true);
        Assert.True(m.Next(now: 95, alert: Alert(0), quiet: false, carried: false) is null, "landing replays no set-down");
        Assert.True(m.BoardAtFeet && m.RestingBoard == SignBeat.March, "still lying flat");
        Assert.True(m.Next(now: 100, alert: Alert(0), quiet: false, carried: false) is null, "and he does not march again");
    }

    [Theory]
    [InlineData(3.0)]
    [InlineData(8.0)]
    [InlineData(90.0)]
    public void LadderAnsweredWhileCarriedPutsNothingAway(double upTo)
    {
        // Review: answered while carried, PutAway played on landing with a board popping into his paws
        // though he had no board while carried. There is no note to tidy: no put-away, nothing left over.
        var l = new SignLadder();
        WalkLadder(l, upTo);
        l.Next(now: upTo + 1, alert: Alert(0), quiet: false, carried: true);
        Assert.True(l.Next(now: upTo + 4, alert: null, quiet: false, carried: false) is null, $"answered while carried (at {upTo}): no put-away on landing");
        Assert.True(!l.BoardAtFeet && !l.WantsStage(alert: null), "no note left, nothing to tidy");
        Assert.True(l.Next(now: upTo + 6, alert: null, quiet: false, carried: false) is null, "and nothing after");
        Assert.True(l.Next(now: upTo + 60, alert: Alert(upTo + 50), quiet: false, carried: false) == SignBeat.Write, "a later request starts a fresh run");
    }

    [Fact] public void AnsweredWithNoCarryPutsAwayAsBefore()
    {
        // Answered with no carry in between: put-away as before (paws, or poof at his feet).
        var held = new SignLadder(); WalkLadder(held, 2);
        Assert.True(held.Next(now: 3, alert: null, quiet: false, carried: false) == SignBeat.PutAway, "not carried: tucks it away");
    }

    [Fact] public void OldAlertStartsWithWrite()
    {
        var l = new SignLadder();
        Assert.True(l.Next(now: 1000, alert: Alert(920), quiet: false, carried: false) == SignBeat.Write, "an old alert still starts with writing");
        Assert.True(l.Next(now: 1005, alert: Alert(920), quiet: false, carried: false) == SignBeat.Show, "and showing");
        Assert.True(l.Next(now: 1010, alert: Alert(920), quiet: false, carried: false) == SignBeat.Rest, "not a march");
    }

    [Fact] public void DoneNeedsLongTurn()
    {
        var l = new SignLadder();
        l.Finished(now: 100, turnLength: 10);
        Assert.True(l.Next(now: 101, alert: null, quiet: false, carried: false) is null, "short turns get no sign");
        l.Finished(now: 200, turnLength: 25);
        Assert.True(l.Next(now: 201, alert: null, quiet: false, carried: false) == SignBeat.Done, "a long turn gets done");
        Assert.True(l.Next(now: 205, alert: null, quiet: false, carried: false) == SignBeat.PutAway, "then he puts it away");
        l.Finished(now: 250, turnLength: 60);
        Assert.True(l.Next(now: 251, alert: null, quiet: false, carried: false) is null, "not again within 90 s");
    }

    // Beyond the Swift checks: the preview timing and alert equality the app relies on.

    [Fact] public void PreviewCompressesTheLadder()
    {
        var l = new SignLadder { Timing = SignTiming.Preview };
        var beats = WalkLadder(l, 30);
        Assert.Equal(9, beats.First(b => b.Beat == SignBeat.Point).T);
        Assert.Equal(16, beats.First(b => b.Beat == SignBeat.March).T);
        Assert.Equal((4.0, 25.0, 75.0, 20.0, 20.0, 90.0),
            (SignTiming.Live.RestAfter, SignTiming.Live.PointAt, SignTiming.Live.MarchAt, SignTiming.Live.PointCooldown,
             SignTiming.Live.DoneMinTurn, SignTiming.Live.DoneCooldown));
    }

    [Fact] public void AlertsCompareByValue()
    {
        Assert.Equal(Alert(3) with { Sources = ["Claude"] }, new AlertSummary(AlertKind.Approval, 1, ["tamagocode"], 3) { Sources = ["Claude"] });
        Assert.NotEqual(Alert(3), Alert(3) with { Sources = ["Codex"] });
        Assert.NotEqual(Alert(3), Alert(3) with { Projects = ["api"] });
        Assert.NotEqual(Alert(3), Alert(4));
    }
}
