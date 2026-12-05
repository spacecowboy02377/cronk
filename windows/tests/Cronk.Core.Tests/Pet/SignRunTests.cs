using Cronk.Core.Sessions;
using Cronk.Core.Sign;
using static Cronk.Core.Tests.Pet.PetKit;

namespace Cronk.Core.Tests.Pet;

/// <summary>tests/motion/main.swift <c>signRunChecks</c> and tests/motion/AlertChecks.swift's handwriting, preload, turn and preview checks.</summary>
public class SignRunTests
{
    [Fact]
    public void PutAwayKeepsTheWordsOfTheNoteYouSaw()
    {
        var (q, clock) = Fresh();
        q.Update(Status([Waiting("Q")]));
        var t0 = clock.Now;
        Assert.NotNull(Walk(q, t0, t0 + 8, p => p.Clip == "Life_SignHold"));
        var shown = q.SignMessage.Main;
        Assert.Contains(shown, SignMessages.Question);
        q.Update(Status(null, "reply"));
        Assert.NotNull(Walk(q, t0 + 8, t0 + 22, p => p.Clip == "Life_SignPutAway"));
        Assert.Equal(shown, q.SignMessage.Main);
    }

    [Fact]
    public void ASecondRequestMidRunRestartsItWithANewNote()
    {
        var (two, clock) = Fresh();
        var a = Waiting("A");
        two.Update(Status([a]));
        var r = clock.Now;
        Walk(two, r, r + 20, _ => false);
        two.Pat();
        // (update acts on the real clock, the walk on a simulated one 20 s ahead: look at both.)
        two.Update(Status([a, Waiting("B")]));
        var rewrote = two.Clip == "Life_SignWrite" || Walk(two, r + 20, r + 32, p => p.Clip == "Life_SignWrite") is not null;
        Assert.True(rewrote);
        Assert.Equal(SignMessages.Count(2), two.SignMessage.Main);
    }

    [Fact]
    public void HidingEndsTheRunSoHeComesBackToTheNewRequestOrToNoNote()
    {
        var (gone, clock) = Fresh();
        gone.Update(Status([Waiting("Old")]));
        var g = clock.Now;
        Walk(gone, g, g + 20, _ => false);
        gone.QuietForTrip(); gone.Travelling = true;
        gone.Update(Status());                      // answered while he is away
        gone.Update(Status([Waiting("New")]));
        gone.Travelling = false; gone.Rest();
        Assert.True(gone.Clip == "Life_SignWrite" || Walk(gone, g + 20, g + 34, p => p.Clip == "Life_SignWrite") is not null);
        Assert.Contains(gone.SignMessage.Main, SignMessages.Question);   // the new request's words

        var (back, bClock) = Fresh();
        back.Update(Status([Waiting("Away")]));
        var h = bClock.Now;
        Walk(back, h, h + 20, _ => false);
        back.QuietForTrip(); back.Travelling = true;
        back.Update(Status());
        back.Travelling = false; back.Rest();
        Assert.False(back.Clip.StartsWith("Life_Sign", StringComparison.Ordinal));
        Assert.Null(Walk(back, h + 20, h + 32, p => p.Clip.StartsWith("Life_Sign", StringComparison.Ordinal)));
    }

    [Fact]
    public void OneHandwritingSeedThroughWriteHoldSetDownAndPoint()
    {
        var (pet, clock) = Fresh();
        var t0 = clock.Now;
        pet.At(t0, () => pet.Update(Status([Waiting("seed")])));
        var seeds = new Dictionary<string, ulong>();
        for (var t = t0; t < t0 + 32; t += 0.1)
        {
            pet.Advance(t);
            if (pet.Clip.StartsWith("Life_Sign", StringComparison.Ordinal)) seeds.TryAdd(pet.Clip, pet.SignMessage.Seed);
        }
        foreach (var beat in new[] { "Life_SignWrite", "Life_SignHold", "Life_SignSetDown", "Life_SignPoint" }) Assert.Contains(beat, seeds.Keys);
        Assert.Single(seeds.Values.Distinct());
    }

    [Fact]
    public void AFreshRequestPreloadsWriteAndALongTurnPreloadsDone()
    {
        var art = new TestArt();
        var (waiter, _) = Fresh(art: art);
        waiter.Update(Status([Waiting("preload")]));
        Assert.Contains("Life_SignWrite", art.Prepared);

        var doneArt = new TestArt();
        var (worker, clock) = Fresh(art: doneArt);
        var t0 = clock.Now;
        worker.At(t0, () => worker.Update(Turn("work", "preload")));
        worker.At(t0 + 25, () => worker.Update(Turn("done", "preload")));
        Assert.Contains("Life_SignDone", doneArt.Prepared);
    }

    [Fact]
    public void EachProjectsTurnIsTimedOnItsOwn()
    {
        var (pet, clock) = Fresh();
        var t0 = clock.Now;
        pet.At(t0, () => pet.Update(Turn("work", "alpha")));
        pet.At(t0 + 23, () => pet.Update(Turn("work", "beta")));
        pet.At(t0 + 25, () => pet.Update(Turn("done", "beta")));           // beta's turn took 2 s
        Assert.Null(Walk(pet, t0 + 25, t0 + 45, p => p.Clip == "Life_SignDone"));
        pet.At(t0 + 46, () => pet.Update(Turn("done", "alpha")));          // alpha's took 46 s
        Assert.NotNull(Walk(pet, t0 + 46, t0 + 60, p => p.Clip == "Life_SignDone"));

        var (other, oClock) = Fresh();
        var s0 = oClock.Now;
        other.At(s0, () => other.Update(new Update(0, [], [new Activity("work", "Codex", "alpha")], true)));
        other.At(s0 + 30, () => other.Update(Turn("done", "alpha")));
        Assert.Null(Walk(other, s0 + 30, s0 + 45, p => p.Clip == "Life_SignDone"));
    }

    [Fact]
    public void ARealRequestEndsThePreviewAndRestartsTheRunWithItsWords()
    {
        var (pet, clock) = Fresh();
        var t0 = clock.Now;
        pet.At(t0, () => pet.PreviewSign());
        var shown = Walk(pet, t0, t0 + 14, p => p.Clip == "Life_SignHold");
        Assert.NotNull(shown);
        Assert.Contains(pet.SignMessage.Main, SignMessages.Approval);
        pet.At(shown!.Value, () => pet.Update(Status([Waiting("real question")])));
        Assert.NotNull(Walk(pet, shown.Value, shown.Value + 14, p => p.Clip == "Life_SignWrite"));
        Assert.Contains(pet.SignMessage.Main, SignMessages.Question);
    }

    // tests/motion/AlertChecks.swift previewChecks: the launch video signs "my-app"; by default the preview keeps its own.
    [Fact]
    public void ThePreviewsNoteNamesTheProjectItWasGiven()
    {
        var (named, clock) = Fresh();
        var n0 = clock.Now;
        named.At(n0, () => named.PreviewSign(project: "my-app"));
        Assert.NotNull(Walk(named, n0, n0 + 14, p => p.Clip == "Life_SignHold"));
        Assert.Equal("my-app", named.SignMessage.Sub);
    }

    [Fact]
    public void TheNoteInHisPawsHasHandwritingAndTheRestingNoteIsDrawnAtHisFeet()
    {
        var (pet, clock) = Fresh();
        pet.Update(Status([Waiting("ink")]));
        var t0 = clock.Now;
        Assert.NotNull(Walk(pet, t0, t0 + 10, p => p.Clip == "Life_SignHold"));
        var held = pet.Scene();
        Assert.NotNull(held.Sign);
        Assert.NotEmpty(held.Sign!.Plan.Strokes);
        Assert.NotNull(Walk(pet, t0 + 10, t0 + 24, p => p.NoteAtFeet is not null && p.Clip == "Standing_Idle"));
        var note = pet.Scene().Note;
        Assert.NotNull(note);
        Assert.Equal("Life_SignSetDown", note!.Clip);
        Assert.NotNull(note.Sign);
        Assert.Null(note.Poof);
    }
}
