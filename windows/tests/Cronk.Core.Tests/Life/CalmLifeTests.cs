using Cronk.Core.Life;
using static Cronk.Core.Tests.Life.CalmKit;

namespace Cronk.Core.Tests.Life;

/// <summary>
/// tests/calm/main.swift: the scheduler that decides what he does when nothing else wants him.
/// Decisions come once a second; the dice always roll the middle of a range.
/// </summary>
public class CalmLifeTests
{
    [Fact] public void CalmStartsQuiet()
    {
        var calm = new CalmLife(now: 0, roll: Middle);
        Assert.True(AllBaseline(Run(calm, to: 14)), "the first 14 s are calm");
    }

    [Fact] public void WokeUpReschedulesNaps()
    {
        // Something else woke him (an alert, your cursor): the scheduler hears of it, so naps still
        // come later and nothing bursts out right after.
        var calm = new CalmLife(now: 0, roll: Middle);
        var nap = First(Run(calm, to: 600), CalmBeat.Nap);
        Assert.True(nap is not null, "he naps");
        calm.WokeUp(now: nap.Value + 10);
        var after = Run(calm, from: nap.Value + 11, to: nap.Value + 11 + 800);
        Assert.True(after.Any(b => b.Beat == CalmBeat.Nap), "he naps again later");
        Assert.True(AllBaseline(after.Take(14)), "he breathes after waking");
    }

    [Fact] public void FidgetsSpaceOut()
    {
        var calm = new CalmLife(now: 0, roll: Middle);
        var beats = Run(calm, to: 600).Where(b => Starts.Contains(b.Beat)).ToList();
        var fidgets = beats.Zip(beats.Skip(1)).Where(p => p.First.Beat == CalmBeat.Fidget && p.Second.Beat == CalmBeat.Fidget).ToList();
        Assert.True(fidgets.Count > 0, "fidgets happen");
        Assert.True(fidgets.All(p => p.Second.T - p.First.T is >= 15 and <= 40), "fidgets 15-40 s apart");
    }

    [Fact] public void MomentsAreRare()
    {
        CalmLife idle = new(now: 0, roll: Middle), busy = new(now: 0, roll: Middle);
        var free = Run(idle, to: 900).Count(b => b.Beat is CalmBeat.Moment or CalmBeat.Activity);
        var working = Run(busy, to: 900, working: true).Count(b => b.Beat is CalmBeat.Moment or CalmBeat.Activity);
        Assert.True(free is >= 2 and <= 7, $"2-7 bigger moments in 15 minutes ({free})");
        Assert.True(working < free, $"fewer while you work ({working} vs {free})");
    }

    [Fact] public void WorkingSpacesMoments()
    {
        var calm = new CalmLife(now: 0, roll: Middle);
        var moments = Run(calm, to: 1800, working: true).Where(b => b.Beat == CalmBeat.Moment).Select(b => b.T).ToList();
        Assert.True(moments.Count >= 2, "moments still come while you work");
        Assert.True(moments.Zip(moments.Skip(1)).All(p => p.Second - p.First >= 240), "at least 4 minutes apart while you work");
    }

    [Fact] public void NapsComeAndEnd()
    {
        var calm = new CalmLife(now: 0, roll: Middle);
        var beats = Run(calm, to: 1000);
        var nap = First(beats, CalmBeat.Nap);
        Assert.True(nap is not null, "he naps");
        Assert.True(nap is >= 360 and <= 720, $"a nap 6-12 minutes into calm ({nap})");
        var wake = First(beats, CalmBeat.Wake, after: nap.Value);
        Assert.True(wake is not null, "he wakes");
        Assert.True(wake - nap is >= 60 and <= 180, $"sleeps 1-3 minutes ({wake - nap})");
        Assert.True(beats.Where(b => b.T > nap && b.T < wake).All(b => b.Beat == CalmBeat.Sleep), "asleep until then");
    }

    [Fact] public void NearWakesHim()
    {
        var calm = new CalmLife(now: 0, roll: Middle);
        var nap = First(Run(calm, to: 1000), CalmBeat.Nap);
        Assert.True(nap is not null, "he naps");
        var later = calm;
        Assert.Equal(CalmBeat.Wake, later.Next(now: nap.Value + 5, working: false, near: true, inputIdle: 0, asleep: true));
    }

    [Fact] public void AwaySleepWaitsForYou()
    {
        var calm = new CalmLife(now: 0, roll: Middle);
        Assert.Equal(CalmBeat.Sleep, calm.Next(now: 20, working: false, near: false, inputIdle: 301, asleep: false));
        var back = Run(calm, from: 21, to: 621, asleep: true);
        Assert.True(back.All(b => b.Beat == CalmBeat.Sleep), "coming back to the PC doesn't wake him");
        Assert.Equal(CalmBeat.Wake, calm.Next(now: 622, working: false, near: true, inputIdle: 0, asleep: true));
    }

    [Fact] public void NearHoldsEverything()
    {
        var calm = new CalmLife(now: 0, roll: Middle);
        _ = Run(calm, to: 26);
        Assert.Equal(CalmBeat.Baseline, calm.Next(now: 28, working: false, near: true, inputIdle: 0, asleep: false));
        Assert.True(AllBaseline(Run(calm, from: 29, to: 33)), "nor for 5 s after you leave");
        Assert.True(Run(calm, from: 34, to: 40).Any(b => b.Beat == CalmBeat.Fidget), "then he carries on");
    }

    [Fact] public void NoBurstAfterAJump()
    {
        var calm = new CalmLife(now: 0, roll: Middle);
        _ = Run(calm, to: 100);
        var after = Run(calm, from: 4000, to: 4060);
        Assert.True(after.Count(b => Starts.Contains(b.Beat)) <= 1, "one thing after a long jump, not a burst");
    }

    [Fact] public void PreviewIsLiveSpedUp()
    {
        // The preview is his day at six times speed, so Walter can watch a whole cycle in 3 minutes.
        CalmTiming live = CalmTiming.Live, fast = CalmTiming.Preview;
        static ClosedRange Sixth(ClosedRange r) => new(r.LowerBound / 6, r.UpperBound / 6);
        Assert.True(fast.Fidget == Sixth(live.Fidget) && fast.Moment == Sixth(live.Moment), "fidgets and moments a sixth");
        Assert.Equal(Sixth(live.MomentWorking), fast.MomentWorking);
        Assert.True(fast.NapEvery == Sixth(live.NapEvery) && fast.NapLength == Sixth(live.NapLength), "naps a sixth");
        Assert.Equal(live.Settle / 6, fast.Settle);
        // Away is about you, not his day: watching the preview without touching the mouse mustn't
        // put him to sleep after 50 s.
        Assert.Equal(live.Away, fast.Away);
        Assert.Equal(live.Activity, fast.Activity);
    }

    [Fact] public void ActivitiesMixIn()
    {
        // Walter: reading "not more than 1 minute", and "we still want variety": one bigger moment in
        // three is an activity he sticks with, the others stay his varied routines.
        Assert.Equal(new ClosedRange(30, 60), CalmTiming.Live.Activity);
        var calm = new CalmLife(now: 0, roll: Middle);
        var big = Run(calm, to: 3600).Select(b => b.Beat).Where(b => b is CalmBeat.Moment or CalmBeat.Activity).ToList();
        Assert.True(big.Count >= 9, $"enough bigger moments in an hour ({big.Count})");
        Assert.True(big.Select((beat, i) => (i % 3 == 2) == (beat == CalmBeat.Activity)).All(ok => ok),
            $"every third is an activity ({string.Join(", ", big)})");
    }

    [Fact] public void ActivityEndBreathes()
    {
        // A session runs up to a minute, long enough for a fidget to fall due: when it ends he breathes
        // first rather than going straight into another routine.
        var calm = new CalmLife(now: 0, roll: Middle);
        double? began = null;
        for (var t = 0.0; t <= 3600 && began is null; t += 1)
            if (calm.Next(now: t, working: false, near: false, inputIdle: 0, asleep: false) == CalmBeat.Activity) began = t;
        Assert.True(began is not null, "an activity comes");
        // Calm life isn't asked while he reads (the activity plays its pieces), only when it ends.
        calm.Finished(now: began.Value + 60);
        Assert.True(AllBaseline(Run(calm, from: began.Value + 61, to: began.Value + 74)), "he breathes after an activity");
    }

    [Fact] public void RetimeRestartsTheSchedule()
    {
        // Switching timing re-rolls what's due from now, so a preview shows moments and a nap at once
        // rather than waiting out the live schedule.
        var calm = new CalmLife(now: 0, roll: Middle);
        _ = Run(calm, to: 100);
        calm.Retime(CalmTiming.Preview, now: 100);
        Assert.Equal(CalmTiming.Preview, calm.Timing);
        var fast = Run(calm, from: 101, to: 280);
        Assert.True(fast.Any(b => b.Beat == CalmBeat.Moment), "a moment within the preview");
        Assert.True(fast.Any(b => b.Beat == CalmBeat.Nap), "a nap within the preview");
        calm.Retime(CalmTiming.Live, now: 281);
        Assert.True(AllBaseline(Run(calm, from: 282, to: 296)), "back to live, he breathes first");
    }

    [Fact] public void KnowsAnActivityComesNext()
    {
        // So the app can decode that session's opening ahead, as it does a moment's routine.
        var calm = new CalmLife(now: 0, roll: Middle);
        int right = 0, wrong = 0;
        for (var t = 0.0; t <= 3600; t += 1)
        {
            var expected = calm.ActivityIsNext;
            var beat = calm.Next(now: t, working: false, near: false, inputIdle: 0, asleep: false);
            if (beat is CalmBeat.Moment or CalmBeat.Activity)
            {
                if (expected == (beat == CalmBeat.Activity)) right++; else wrong++;
            }
        }
        Assert.True(wrong == 0 && right >= 9, $"told ahead which bigger moment is an activity ({right} right, {wrong} wrong)");
    }

    [Fact] public void TheDefaultDiceStayInTheirRange()
    {
        // Not in the Swift checks: the unpinned dice (Swift's Double.random(in:)) land inside each range.
        var calm = new CalmLife(now: 0);
        var beats = Run(calm, to: 3600);
        var fidgets = beats.Where(b => b.Beat == CalmBeat.Fidget).Select(b => b.T).ToList();
        Assert.True(fidgets.Count > 0, "fidgets happen with real dice");
        Assert.True(fidgets[0] is >= 15 and <= 40, $"the first fidget within 15-40 s ({fidgets[0]})");
    }
}
