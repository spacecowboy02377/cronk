using Cronk.Core.Art;
using Cronk.Core.Life;
using Cronk.Core.Pet;
using static Cronk.Core.Tests.Pet.PetKit;

namespace Cronk.Core.Tests.Pet;

/// <summary>tests/motion/main.swift: <c>calmLifeChecks</c>, <c>calmPreviewReverts</c> and <c>readingChecks</c>.</summary>
public class CalmCompanyTests
{
    private static readonly IReadOnlyDictionary<string, RoutineInfo> Routines = new IdleRepertoire(TestArt.RepoClips).Routines;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ThirteenQuietMinutesHoldAFewRoutinesAMinuteAndANap(int seed)
    {
        var (quiet, clock) = Fresh(seed);
        var q0 = clock.Now;
        int starts = 0;
        var napped = false;
        var last = quiet.Clip;
        for (var step = 0.0; step <= 780; step += 0.25)
        {
            quiet.Advance(q0 + step);
            if (quiet.Clip == last) continue;
            last = quiet.Clip;
            if (Routines.ContainsKey(last)) starts++;
            if (last == "Sleep_Down") napped = true;
        }
        Assert.InRange(starts, 13, 39);
        Assert.True(napped);
    }

    [Fact]
    public void YourCursorMidFidgetLetsHimFinishThenPeer()
    {
        var fidgets = Routines.Where(r => CalmGroup.Fidget.Contains(r.Value.Family)).Select(r => r.Key).ToHashSet();
        var (fidgety, clock) = Fresh();
        var f0 = clock.Now;
        var began = Walk(fidgety, f0, f0 + 90, p => fidgets.Contains(p.Clip));
        Assert.NotNull(began);
        fidgety.NoticePointer(true, true, began!.Value); fidgety.NoticePointer(true, true, began.Value + 0.4);
        Assert.NotNull(Walk(fidgety, began.Value + 0.4, began.Value + 9, p => p.Clip == "Desk_Peer"));
    }

    [Fact]
    public void HeNoticesYouWhileASessionWorksAndSitsOrWakesFirst()
    {
        var (worker, clock) = Fresh();
        worker.Update(Status(null, null, busy: true));
        var w0 = clock.Now;
        worker.NoticePointer(true, true, w0); worker.NoticePointer(true, true, w0 + 0.4);
        Assert.True(worker.Clip == "Desk_Peer" || Walk(worker, w0 + 0.4, w0 + 9, p => p.Clip == "Desk_Peer") is not null);

        var (stander, sClock) = Fresh();
        stander.Act("Standing_Idle", 0, facingLeft: false);
        var s0 = sClock.Now;
        stander.NoticePointer(true, true, s0); stander.NoticePointer(true, true, s0 + 0.4);
        Assert.Equal("Sit_Down", stander.Clip);
        Assert.NotNull(Walk(stander, s0 + 0.4, s0 + 4, p => p.Clip == "Desk_Peer"));

        var (napper, nClock) = Fresh();
        napper.Act("Sleep_Back", 0, facingLeft: false);
        var n0 = nClock.Now;
        napper.NoticePointer(true, true, n0); napper.NoticePointer(true, true, n0 + 0.4);
        Assert.Equal("Sleep_Up", napper.Clip);
        Assert.NotNull(Walk(napper, n0 + 0.4, n0 + 4, p => p.Clip == "Desk_Peer"));
    }

    [Fact]
    public void ABusySessionDoesNotWakeHimButAnAlertDoes()
    {
        var (dozer, _) = Fresh();
        dozer.Act("Sleep_Back", 0, facingLeft: false);
        dozer.Update(Status(null, null, busy: true)); Assert.Equal("Sleep_Back", dozer.Clip);

        var (sleeper, clock) = Fresh();
        sleeper.Act("Sleep_Back", 0, facingLeft: false);
        sleeper.Update(Status([Waiting("Q")])); Assert.Equal("Sleep_Up", sleeper.Clip);
        Assert.NotNull(Walk(sleeper, clock.Now, clock.Now + 6, p => p.Clip == "Life_SignWrite"));
    }

    [Fact]
    public void AwayFromThePcHeSleepsAndOnlyYourCursorWakesHim()
    {
        var idle = 301.0;
        var (away, clock) = Fresh(idle: () => idle);
        var a0 = clock.Now;
        Assert.NotNull(Walk(away, a0, a0 + 12, p => p.Clip == "Sleep_Back"));
        idle = 0;
        Assert.Null(Walk(away, a0 + 12, a0 + 312, p => p.Clip is not ("Sleep_Back" or "Sleep_Down")));
        away.NoticePointer(true, true, a0 + 312); away.NoticePointer(true, true, a0 + 312.4);
        Assert.Equal("Sleep_Up", away.Clip);
    }

    // A berry holds calm life only for the catch: no routine starts before the chomp, and calm life takes over right after it.
    [Fact]
    public void ABerryHoldsCalmLifeOnlyForTheCatch()
    {
        var (feeder, clock) = Fresh();
        feeder.BerryDesk = new TestBerryDesk();
        feeder.Act("Standing_Idle", 0, facingLeft: true);
        feeder.GiveBerry(new PointD(300, 300));
        var p0 = clock.Now;
        Assert.Null(Walk(feeder, p0, p0 + 1.6, p => Routines.ContainsKey(p.Clip)));
        Assert.True(feeder.Feeding);
        feeder.Advance(p0 + 2.2);
        Assert.False(feeder.Feeding);
        Assert.Equal(1, feeder.Catches);
    }

    [Fact]
    public void PreviewCalmLifeRunsAtSixTimesSpeedForThreeMinutes()
    {
        var (pet, clock) = Fresh();
        var now = clock.Now;
        pet.At(now, pet.PreviewCalm);
        Assert.Equal(CalmTiming.Preview, pet.Calm.Timing);
        pet.Advance(now + 90); Assert.Equal(CalmTiming.Preview, pet.Calm.Timing);
        pet.Advance(now + 181); Assert.Equal(CalmTiming.Live, pet.Calm.Timing);
    }

    /// <summary>Plays a reading session until he is back at his seated idle: each clip as it begins, with the time it began.</summary>
    private static List<(string Clip, double At)> ReadSession(Companion pet, double start, double limit = 70, Action<double>? during = null)
    {
        var played = new List<(string, double)> { (pet.Clip, start) };
        for (var t = start; t < start + limit;)
        {
            t += 1.0 / 30; during?.Invoke(t); pet.Advance(t);
            if (pet.Clip != played[^1].Item1) played.Add((pet.Clip, t));
            if (pet.Clip is "Desk_Idle" or "Desk_Peer" or "Stand_Up") break;
        }
        return played;
    }

    [Fact]
    public void ReadingIsOpenedStrungTogetherAndClosedInsideTheMinute()
    {
        var names = TestArt.RepoClips.Keys.Where(k => k.StartsWith("Calm_Read_", StringComparison.Ordinal)).ToHashSet();
        Assert.Equal(7, names.Count);
        double Seconds(string name) => (double)TestArt.RepoClips[name].Frames / TestArt.RepoClips[name].Fps;
        var (pet, clock) = Fresh();
        var now = clock.Now;
        pet.Act("Desk_Idle", 0, facingLeft: true);
        pet.At(now, () => pet.PreviewActivity("Read", 40));
        var played = ReadSession(pet, now);
        var clips = played.Select(p => p.Clip).ToList();
        var middles = clips.Skip(1).TakeWhile(c => c != "Calm_Read_Finish").ToList();
        Assert.Equal("Calm_Read_Start", clips[0]);
        Assert.Contains("Calm_Read_Finish", clips);
        Assert.Equal("Desk_Idle", clips[^1]);
        Assert.True(middles.Count >= 5 && middles.All(m => names.Contains(m) && m != "Calm_Read_Start"));
        // Back at his idle when the pieces add up: nothing repeated unseen, nothing cut short; within 40 s.
        double session = played[^1].At - now, pieces = clips.SkipLast(1).Sum(Seconds), tick = clips.Count / 30.0 + 0.1;
        Assert.True(Math.Abs(session - pieces) < tick && session <= 40 + tick, $"session {session}, pieces {pieces}");
    }

    [Fact]
    public void YourCursorOrAnAlertMidReadClosesTheBookFirst()
    {
        var (near, nClock) = Fresh();
        var n0 = nClock.Now;
        near.Act("Desk_Idle", 0, facingLeft: true);
        near.At(n0, () => near.PreviewActivity("Read", 60));
        var noticed = ReadSession(near, n0, during: t => { if (t > n0 + 5) near.NoticePointer(true, true, t); });
        var finish = noticed.First(p => p.Clip == "Calm_Read_Finish");
        Assert.True(finish.At < n0 + 5 + 6.2);
        Assert.Equal("Desk_Peer", noticed[^1].Clip);

        var (alert, aClock) = Fresh();
        var a0 = aClock.Now;
        alert.Act("Desk_Idle", 0, facingLeft: true);
        alert.At(a0, () => alert.PreviewActivity("Read", 60));
        var raised = false;
        var called = ReadSession(alert, a0, during: t =>
        {
            if (t > a0 + 8 && !raised) { raised = true; alert.Update(Status([Waiting("read-alert")])); }
        });
        var closed = called.First(p => p.Clip == "Calm_Read_Finish");
        Assert.True(closed.At < a0 + 8 + 6.2);
        Assert.Equal("Stand_Up", called[^1].Clip);
        alert.Advance(called[^1].At + 1.2); Assert.Equal("Life_SignWrite", alert.Clip);
    }
}
