using Cronk.Core.Motion;
using Cronk.Core.Pet;
using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Pet.PetKit;

namespace Cronk.Core.Tests.Pet;

/// <summary>tests/motion/main.swift <c>treatChecks</c> and <c>quietMeals</c>, on a desk without real windows.</summary>
public class BerryTreatTests
{
    private static readonly RectD Screen = TestWindow.Screen;
    private static readonly PointD FarLeft = new(Screen.MinX + 20, Screen.MidY);
    private static readonly PointD Right = new(300, 300);

    private static RectD Centred(int percent)
    {
        double w = Math.Round(DesignSpace.Design.Width * percent / 100.0), h = Math.Round(DesignSpace.Design.Height * percent / 100.0);
        return new RectD(Screen.MidX - w / 2, Screen.MidY - h / 2, w, h);
    }

    private static (Companion Pet, TestClock Clock, TestWindow Window, TestBerryDesk Desk) Rig(int percent = 100)
    {
        var (pet, clock) = Fresh();
        var window = new TestWindow(Centred(percent));
        var desk = new TestBerryDesk();
        pet.Window = window; pet.BerryDesk = desk;
        return (pet, clock, window, desk);
    }

    /// <summary>A pet off any window, as tests/motion's <c>fresh()</c>: desk points are design points.</summary>
    private static (Companion Pet, TestClock Clock) Bare()
    {
        var (pet, clock) = Fresh();
        pet.BerryDesk = new TestBerryDesk();
        return (pet, clock);
    }

    private static PointD OnDesk(TestWindow window, PointD design) =>
        window.Frame.Origin + design * (window.Frame.Width / DesignSpace.Design.Width);

    /// <summary>
    /// Steps him tick by tick from <paramref name="time"/> until the frame he shows is his catch's bite frame; true when
    /// the berry on screen then sits within 1.5 pt of the lips drawn on that frame. Measured on what is shown, not on
    /// the arc's own target.
    /// </summary>
    private static bool LandsInLips(Companion pet, TestWindow window, TestBerryDesk desk, double time)
    {
        if (TestArt.RepoClips.GetValueOrDefault(pet.Clip) is not { Bite: { } bite } info) return false;
        for (var k = 1; pet.FrameNumber < bite && k < 400; k++) pet.Advance(time + k / 60.0);
        if (pet.FrameNumber != bite || desk.Centre is not { } berry) return false;
        var lips = OnDesk(window, DeskMotion.Lip(info, pet.FrameNumber, pet.Picture, pet.Mirrored));
        return double.Hypot(berry.X - lips.X, berry.Y - lips.Y) <= 1.5 * window.PixelsPerPoint;
    }

    // The arc is solved: from either side, at every size, the berry meets his lips on the bite frame. A cursor on his face
    // or his belly still gives a full toss, and the berry always comes from in front of him, never from under his feet.
    [Theory]
    [InlineData(70)]
    [InlineData(150)]
    [InlineData(100)]
    public void TheArcIsSolvedFromEitherSideAtEverySize(int percent)
    {
        var (pet, _, window, _) = Rig(percent);
        pet.Act("Standing_Idle", 0, facingLeft: true);
        foreach (var left in new[] { false, true })
            foreach (var name in new[] { "Berry_Hop", "Berry_Scoop" })
            {
                var info = TestArt.RepoClips[name];
                var mouth = OnDesk(window, DeskMotion.Lip(info, info.Bite!.Value, DesignSpace.PetPicture, left));
                var belly = OnDesk(window, new PointD(left ? 112 : 132, 60));
                foreach (var cursor in new[] { new PointD(left ? Screen.MinX + 15 : Screen.MaxX - 15, Screen.MidY), new PointD(mouth.X + (left ? 3 : -3), mouth.Y), belly })
                {
                    var shot = pet.TreatShot(cursor, name)!;
                    Assert.Equal((name, left), (shot.Clip, shot.Mirrored));
                    var end = shot.Point(shot.BiteTime);
                    Assert.True(double.Hypot(end.X - mouth.X, end.Y - mouth.Y) <= 1, $"{cursor} ends in his lips");
                    Assert.True(double.Hypot(shot.Origin.X - shot.Target.X, shot.Origin.Y - shot.Target.Y) >= BerryShot.MinimumToss * shot.Scale - 0.01);
                    Assert.True(left ? shot.Origin.X < shot.Target.X : shot.Origin.X > shot.Target.X, $"{cursor} starts in front");
                    var rise = Math.Atan2(shot.Origin.Y - shot.Target.Y, Math.Abs(shot.Origin.X - shot.Target.X)) * 180 / Math.PI;
                    Assert.InRange(rise, BerryShot.LowestAngle - 0.01, BerryShot.HighestAngle + 0.01);
                }
            }
    }

    // No berry while his sign still has something to do: a "done!" still due (he finishes his routine first).
    [Fact]
    public void NoBerryWhileADoneIsStillDue()
    {
        var (due, clock) = Bare();
        due.Act("Life_DustOff", 40, facingLeft: true);
        var u0 = clock.Now;
        due.At(u0, () => due.Update(Turn("work", "berry-due")));
        due.At(u0 + 30, () => due.Update(Turn("done", "berry-due")));
        Assert.Equal("Life_DustOff", due.Clip);
        Assert.False(due.CanGiveBerry);
    }

    // One click, one catch; a second berry meanwhile is ignored, and so is grabbing him. On the tick that shows his bite
    // frame, the berry sits in the lips drawn on it. The next berry gets the other catch: hop and scoop take turns.
    [Fact]
    public void OneClickGivesOneCatchAndHopAndScoopTakeTurns()
    {
        var (pet, clock, window, desk) = Rig();
        pet.Act("Standing_Idle", 0, facingLeft: true);
        Assert.True(pet.CanGiveBerry);
        var t0 = clock.Now;
        pet.GiveBerry(FarLeft);
        var first = pet.Clip;
        Assert.StartsWith("Berry_", first, StringComparison.Ordinal);
        Assert.True(pet.Feeding); Assert.False(pet.CanGiveBerry);
        pet.GiveBerry(FarLeft);
        Assert.Equal(first, pet.Clip);
        pet.Advance(t0 + 0.4);
        Assert.True(desk.IsShowing); Assert.Equal(0, pet.Catches);

        var belly = OnDesk(window, new PointD(122, 76));
        pet.BeginDrag(belly); pet.Drag(new PointD(belly.X + 30, belly.Y + 20));
        Assert.False(pet.IsCarrying); Assert.False(pet.IsPressed); Assert.True(pet.Feeding);

        Assert.True(LandsInLips(pet, window, desk, t0 + 0.4));
        pet.Advance(t0 + 0.97);
        Assert.Equal(1, pet.Catches); Assert.False(desk.IsShowing);
        pet.Advance(t0 + 2);
        Assert.False(pet.Feeding); Assert.NotEqual(first, pet.Clip); Assert.True(pet.CanGiveBerry);

        clock.Now = t0 + 3;
        pet.Act("Standing_Idle", 0, facingLeft: false);
        pet.GiveBerry(FarLeft);
        Assert.Equal(first == "Berry_Hop" ? "Berry_Scoop" : "Berry_Hop", pet.Clip);
        Assert.True(pet.Mirrored);                                   // from the left, he faces left
        var t1 = clock.Now;
        pet.Advance(t1 + 0.97); Assert.Equal(2, pet.Catches);
        pet.Advance(t1 + 2); Assert.False(pet.Feeding);
    }

    // Mid-routine, seated or asleep, he gets ready first; the berry flies once he stands.
    [Theory]
    [InlineData("Life_DustOff", "Berry_Hop")]
    [InlineData("Life_PawWash", "Stand_Up")]
    [InlineData("Sleep_Back", "Sleep_Up")]
    public void BusySeatedOrAsleepHeGetsReadyFirst(string clip, string first)
    {
        var (busy, clock) = Bare();
        busy.Act(clip, clip == "Sleep_Back" ? 0 : 40, facingLeft: true);
        busy.GiveBerry(Right);
        Assert.Equal(first, busy.Clip); Assert.True(busy.Feeding);
        var b0 = clock.Now;
        Assert.NotNull(Walk(busy, b0, b0 + 10, p => p.Catches == 1));
    }

    [Fact]
    public void MidBookHeStandsUp()
    {
        var (reader, clock) = Bare();
        reader.Act("Desk_Idle", 0, facingLeft: true);
        reader.At(clock.Now, () => reader.PreviewActivity("Read", 40));
        clock.Now += 3; reader.Advance(clock.Now);
        reader.GiveBerry(Right);
        Assert.Equal("Stand_Up", reader.Clip); Assert.True(reader.Feeding);
    }

    // A request that comes in while he gets up or mid-catch waits for the chomp; then the sign.
    [Theory]
    [InlineData("Standing_Idle")]
    [InlineData("Life_PawWash")]
    public void ARequestWaitsForTheChompThenTheSign(string start)
    {
        var (eater, clock) = Bare();
        eater.Act(start, start == "Standing_Idle" ? 0 : 40, facingLeft: true);
        eater.GiveBerry(Right);
        eater.Update(Status([Waiting($"mid-{start}")]));
        Assert.True(eater.Feeding);
        var e0 = clock.Now;
        Assert.NotNull(Walk(eater, e0, e0 + 10, p => p.Catches == 1));
        Assert.NotNull(Walk(eater, e0 + 10, e0 + 20, p => p.Clip.StartsWith("Life_Sign", StringComparison.Ordinal)));
    }

    // A celebration, a nudge or a shake is cut short softly, not with a pop.
    [Theory]
    [InlineData("New_Chat")]
    [InlineData("Nudge_Tap")]
    [InlineData("Water_Shake")]
    public void ACelebrationANudgeOrAShakeIsCutShortSoftly(string clip)
    {
        var (party, _) = Bare();
        var cuts = 0;
        party.OnSoftCut = () => cuts++;
        party.Act(clip, 40, facingLeft: false);
        party.GiveBerry(Right);                                      // from his right: he already faces it
        Assert.StartsWith("Berry_", party.Clip, StringComparison.Ordinal);
        Assert.False(party.Mirrored);
        Assert.True(party.Crossfading); Assert.NotNull(party.CutAlpha);
        Assert.Equal(1, cuts);
    }

    // A berry from behind him turns him round with a soft cut as his catch starts, not a snap.
    [Fact]
    public void ABerryFromBehindTurnsHimWithASoftCut()
    {
        var (turner, clock) = Bare();
        turner.Act("Desk_Idle", 0, facingLeft: true);
        var w0 = clock.Now;
        turner.At(w0, () => turner.GiveBerry(Right));
        var turned = Walk(turner, w0, w0 + 3, p => p.Clip.StartsWith("Berry_", StringComparison.Ordinal), step: 1.0 / 60);
        Assert.NotNull(turned);
        Assert.False(turner.Mirrored);
        turner.At(turned!.Value, () => Assert.True(turner.Crossfading));
    }

    // Going home mid-catch ends the treat: no berry is left on screen.
    [Fact]
    public void LeavingTheScreenMidCatchEndsTheTreat()
    {
        var (pet, clock, _, desk) = Rig();
        pet.Act("Standing_Idle", 0, facingLeft: true);
        pet.GiveBerry(FarLeft);
        pet.Advance(clock.Now + 0.3);
        Assert.True(desk.IsShowing);
        pet.QuietForTrip();
        Assert.False(pet.Feeding); Assert.False(desk.IsShowing);
    }

    // Resized, or moved by a display change, mid-flight: the berry re-aims and still lands in his lips.
    [Theory]
    [InlineData("resize")]
    [InlineData("moved")]
    public void AResizeOrAMoveMidFlightReAimsTheBerry(string change)
    {
        var (pet, clock, window, desk) = Rig();
        pet.Act("Standing_Idle", 0, facingLeft: true);
        var r0 = clock.Now;
        pet.At(r0, () => pet.GiveBerry(FarLeft));
        pet.Advance(r0 + 0.3);
        if (change == "resize") window.SetFrame(window.Frame with { Width = 366, Height = 336 });
        else window.SetOrigin(new PointD(200, -900));
        pet.RetargetTreat();
        Assert.True(pet.Feeding); Assert.True(desk.IsShowing);
        Assert.True(LandsInLips(pet, window, desk, r0 + 0.3));
        pet.Advance(r0 + 2);
        Assert.False(pet.Feeding);
    }

    // Resized while he gets up, even to the size he has, the berry waits and flies at his new size.
    [Fact]
    public void ResizedWhileHeGetsUpTheBerryFliesAtHisNewSize()
    {
        var (pet, clock, window, desk) = Rig();
        pet.Act("Desk_Idle", 0, facingLeft: true);
        var g0 = clock.Now;
        pet.At(g0, () => pet.GiveBerry(FarLeft));
        Assert.Equal("Stand_Up", pet.Clip);
        pet.RetargetTreat(); Assert.True(pet.Feeding);
        window.SetFrame(window.Frame with { Width = 366, Height = 336 });
        pet.RetargetTreat(); Assert.True(pet.Feeding);
        var up = Walk(pet, g0, g0 + 3, p => p.Clip.StartsWith("Berry_", StringComparison.Ordinal), step: 1.0 / 60);
        Assert.NotNull(up);
        Assert.True(LandsInLips(pet, window, desk, up!.Value));
        pet.Advance(up.Value + 2);
        Assert.False(pet.Feeding);
    }

    // While a request waits there are no berries. Answered, the line comes back once he has put his note away.
    [Fact]
    public void NoBerryWhileARequestWaits()
    {
        var (pet, clock, _, _) = Rig();
        pet.Update(Status([Waiting("no-berry")]));
        Assert.False(pet.CanGiveBerry);
        pet.GiveBerry(Right);
        Assert.False(pet.Feeding);
        pet.Update(Status());
        var a0 = clock.Now;
        Assert.NotNull(Walk(pet, a0, a0 + 20, p => p.CanGiveBerry));
        Assert.False(pet.Clip.StartsWith("Life_Sign", StringComparison.Ordinal));
    }

    // A berry can't cut a sign beat: while he shows "done! ♥" there is no berry, so the board never pops back into his
    // paws for a put-away after the chomp.
    [Fact]
    public void NoBerryWhileHeShowsDone()
    {
        var (proud, clock) = Bare();
        var d0 = clock.Now;
        proud.At(d0, () => proud.Update(Turn("work", "berry-done")));
        proud.At(d0 + 30, () => proud.Update(Turn("done", "berry-done")));
        Assert.NotNull(Walk(proud, d0 + 30, d0 + 45, p => p.Clip == "Life_SignDone"));
        Assert.False(proud.CanGiveBerry);
        proud.GiveBerry(Right);
        Assert.False(proud.Feeding);
        Assert.Equal("Life_SignDone", proud.Clip);
    }

    // quietMeals: tokens count quietly, with no level-up show and no berry.
    [Fact]
    public void TokensCountQuietlyWithNoShowAndNoBerries()
    {
        var (pet, clock) = Fresh();
        var desk = new TestBerryDesk();
        pet.BerryDesk = desk;
        var start = clock.Now;
        var meal = new Activity("meal", "Codex", "Desk test", null, 10);
        pet.Update(new Update(25, [], [], true));
        void Quiet()
        {
            Assert.DoesNotContain(pet.Clip, new[] { "Berry_Scoop", "Berry_Hop", "Berry_Tantrum" });
            Assert.False(pet.Feeding); Assert.Equal(0, pet.Catches); Assert.False(desk.IsShowing);
        }
        for (var i = 1; i <= 8; i++)
        {
            pet.Update(new Update(25 + i * 10, [], [meal], true));
            pet.Advance(start + i * 3);
            Quiet();
            Assert.Equal(25 + i * 10, pet.Total);
        }
        pet.Act("Standing_Idle", 0, facingLeft: true);
        pet.Update(new Update(1010, [], [meal], true));
        pet.Advance(start + 50);
        Quiet();
        Assert.Equal(1010, pet.Total);
        Assert.NotEqual("Water_Shake", pet.Clip);
    }
}
