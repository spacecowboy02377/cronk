using Cronk.Core.Motion;
using Cronk.Core.Pet;
using Cronk.Core.Sign;
using Cronk.Core.Tests.Motion;
using static Cronk.Core.Tests.Pet.PetKit;

namespace Cronk.Core.Tests.Pet;

/// <summary>tests/motion/main.swift <c>gestures</c> (the desk half) and tests/motion/AlertChecks.swift <c>carryChecks</c>.</summary>
[Collection(nameof(PackedArt))]
public class PickUpTests(PackedArt packed)
{
    private static readonly RectD Screen = TestWindow.Screen;

    private (Companion Pet, TestClock Clock, TestWindow Window) Rig(int percent = 100)
    {
        var (pet, clock) = Fresh(art: new TestArt(MotionArt.For(packed)));
        double w = Math.Round(244 * percent / 100.0), h = Math.Round(224 * percent / 100.0);
        var window = new TestWindow(new RectD(Screen.MidX - w / 2, Screen.MidY - h / 2, w, h));
        pet.Window = window;
        return (pet, clock, window);
    }

    private static PointD OnDesk(TestWindow window, PointD design) => window.Frame.Origin + design * (window.Frame.Width / 244);

    /// <summary>A point on his body near the middle of his current frame, on the desk.</summary>
    private PointD BodyPoint(Companion pet, TestWindow window)
    {
        var info = TestArt.RepoClips[pet.Clip];
        var rgba = MotionArt.For(packed).Frame(pet.Clip, pet.FrameNumber)!;
        (double D, int X, int Y)? best = null;
        for (var y = 0; y < info.Side; y++)
            for (var x = 0; x < info.Side; x++)
            {
                if (rgba[(y * info.Side + x) * 4 + 3] <= 230) continue;
                var d = double.Hypot(x - info.Side / 2.0, y - info.Side * 0.6);
                if (best is null || d < best.Value.D) best = (d, x, y);
            }
        double u = (best!.Value.X + 0.5) / info.Side, v = (best.Value.Y + 0.5) / info.Side;
        var picture = pet.Picture;
        return OnDesk(window, new PointD(picture.MinX + (pet.Mirrored ? 1 - u : u) * picture.Width, picture.MaxY - v * picture.Height));
    }

    [Theory]
    [InlineData(70)]
    [InlineData(150)]
    [InlineData(100)]
    public void HeIsCarriedByThePinchAndLandsWhereYouLetGo(int percent)
    {
        var (pet, clock, window) = Rig(percent);
        var pin = OnDesk(window, new PointD(DesignSpace.PetPicture.MidX + 10, DesignSpace.PetPicture.MidY - 17));
        var dragTo = new PointD(pin.X - 14, pin.Y + 12);
        var pose = pet.Clip;
        var home = window.Frame.Origin;
        var moved = 0;
        pet.OnMoved = () => moved++;
        pet.BeginDrag(pin); pet.Drag(dragTo);
        Assert.True(pet.IsCarrying); Assert.Equal(pose, pet.Clip); Assert.True(window.Pinching);
        var p = pet.PinOnScreen!.Value;
        Assert.True(double.Hypot(p.X - dragTo.X, p.Y - dragTo.Y) < 1.6);
        pet.Release(dragTo); Assert.False(window.Pinching);
        pet.Advance(clock.Now + 0.5);
        Assert.False(pet.IsCarrying);
        Assert.Equal(244, pet.Bounds.Width, 3);
        Assert.Equal(DeskDrop.Clip, pet.Clip);
        Assert.True(pet.FrameNumber >= DeskDrop.ContactFrame);
        Assert.True(double.Hypot(window.Frame.MinX - home.X + 14, window.Frame.MinY - home.Y - 12) < 1.5);
        Assert.Equal(Math.Round(244 * percent / 100.0), window.Frame.Width, 1);
        Assert.Equal(1, moved);
    }

    [Fact]
    public void ASlowClickIsAClickButHeldStillHeIsPickedUp()
    {
        var (pet, clock, window) = Rig();
        var t = clock.Now;
        var spot = OnDesk(window, new PointD(122, 76));
        pet.At(t, () => pet.BeginDrag(spot));
        pet.Advance(t + 0.12); Assert.False(pet.IsCarrying);
        pet.Advance(t + 0.3); Assert.False(pet.IsCarrying);     // a slow click is still a click
        pet.Advance(t + 0.45); Assert.True(pet.IsCarrying);     // held still, he is picked up
        pet.At(t + 0.5, () => pet.Release(spot));
    }

    [Fact]
    public void AWobblyClickIsAPatNotAPickUp()
    {
        var (pet, _, window) = Rig();
        var spot = OnDesk(window, new PointD(122, 76));
        pet.BeginDrag(spot); pet.Drag(new PointD(spot.X + 4, spot.Y + 3));
        Assert.False(pet.IsCarrying);
        pet.Release(new PointD(spot.X + 4, spot.Y + 3));
        Assert.False(pet.IsCarrying);
        Assert.True(pet.SquishScale.Height < 0.9);
    }

    [Fact]
    public void AFastReleaseStillPlacesHimWhereTheMouseWentUp()
    {
        var (pet, clock, window) = Rig();
        var spot = OnDesk(window, new PointD(122, 76));
        var home = window.Frame.Origin;
        var move = new PointD(spot.X + 100, spot.Y + 6);
        pet.BeginDrag(spot); pet.Drag(new PointD(move.X - 11, move.Y - 4));
        Assert.True(pet.IsCarrying);
        pet.Release(move);
        pet.Advance(clock.Now + 1.1);
        Assert.True(double.Hypot(window.Frame.MinX - home.X - 100, window.Frame.MinY - home.Y - 6) < 1.5);
    }

    [Fact]
    public void DroppedAtTheTopCornerHeStaysOnScreen()
    {
        var (pet, clock, window) = Rig();
        var grip = OnDesk(window, new PointD(122, 76));
        pet.BeginDrag(grip); pet.Release(new PointD(Screen.MaxX - 1, Screen.MaxY - 1));
        pet.Advance(clock.Now + 2);
        Assert.True(Math.Abs(window.Frame.MaxX - Screen.MaxX) < 1 && Math.Abs(window.Frame.MaxY - Screen.MaxY) < 1);
    }

    [Fact]
    public void WhileCarriedTheSceneIsTheCarryAndFallingItBringsItsShadowHome()
    {
        var (pet, clock, window) = Rig();
        var spot = OnDesk(window, new PointD(122, 76));
        pet.BeginDrag(spot); pet.Drag(new PointD(spot.X + 30, spot.Y + 20));
        var carried = pet.Scene();
        Assert.NotNull(carried.Carry);
        Assert.Equal(0, carried.ShadowAlpha);
        Assert.True(carried.Bounds.Width > 244);   // the window grew round the pinch
        pet.Release(new PointD(spot.X + 30, spot.Y + 20));
        pet.Advance(clock.Now + 0.1);
        var falling = pet.Scene();
        Assert.NotNull(falling.Carry);
        Assert.InRange(falling.ShadowAlpha, 0.0001, 0.16);
        Assert.False(pet.WantsMouse);
    }

    // AlertChecks.swift: carrying him mid-alert.

    private double Carried(Companion pet, TestWindow window, double time, bool answering)
    {
        var pin = BodyPoint(pet, window);
        var moved = new PointD(pin.X + 30, pin.Y + 20);
        pet.At(time, () => { pet.BeginDrag(pin); pet.Drag(moved); });
        Assert.True(pet.IsCarrying, "he is picked up");
        var now = time;
        while (now < time + 1) { now += 0.1; pet.Advance(now); }
        if (answering) pet.At(now, () => pet.Update(Status()));
        pet.At(now, () => pet.Release(moved));
        var landing = now;
        while (now < landing + 1.6) { now += 0.1; pet.Advance(now); }
        Assert.False(pet.IsCarrying, "he has landed");
        return now;
    }

    private static bool NotePlays(Companion pet, double from, double span, params string[] clips) =>
        Walk(pet, from, from + span, p => clips.Contains(p.Clip)) is not null;

    [Fact]
    public void ALeaningNoteIsBackAtHisFeetAsItWasWithNoSetDownReplay()
    {
        var (pet, clock, window) = Rig();
        var t0 = clock.Now;
        pet.At(t0, () => pet.Update(Status([Waiting("carry")])));
        var ready = Walk(pet, t0, t0 + 24, p => p.NoteAtFeet?.Beat == SignBeat.Rest && p.Clip == "Standing_Idle");
        Assert.NotNull(ready);
        var landed = Carried(pet, window, ready!.Value, answering: false);
        Assert.Equal(SignBeat.Rest, pet.NoteAtFeet?.Beat);
        var place = pet.NoteAtFeet!.Value.Rect;
        Assert.True(Math.Abs(place.MinX - DesignSpace.PetPicture.MinX) < 0.5 && Math.Abs(place.MinY - DesignSpace.PetPicture.MinY) < 0.5);
        Assert.False(NotePlays(pet, landed, 5, "Life_SignSetDown"));
        Assert.Equal(SignBeat.Rest, pet.NoteAtFeet?.Beat);
    }

    [Fact]
    public void AFlatNoteStaysFlat()
    {
        var (pet, clock, window) = Rig();
        var t0 = clock.Now;
        pet.At(t0, () => pet.Update(Status([Waiting("carry")])));
        var ready = Walk(pet, t0, t0 + 100, p => p.NoteAtFeet?.Beat == SignBeat.March && p.Clip == "Standing_Idle");
        Assert.NotNull(ready);
        var landed = Carried(pet, window, ready!.Value, answering: false);
        Assert.Equal(SignBeat.March, pet.NoteAtFeet?.Beat);
        Assert.False(NotePlays(pet, landed, 5, "Life_SignSetDown"));
        Assert.Equal(SignBeat.March, pet.NoteAtFeet?.Beat);
    }

    [Fact]
    public void ANoteInHisPawsIsSetDownOnLanding()
    {
        var (pet, clock, window) = Rig();
        var t0 = clock.Now;
        pet.At(t0, () => pet.Update(Status([Waiting("carry")])));
        var ready = Walk(pet, t0, t0 + 12, p => p.Clip == "Life_SignHold");
        Assert.NotNull(ready);
        var landed = Carried(pet, window, ready!.Value, answering: false);
        Assert.Null(pet.NoteAtFeet);
        Assert.True(NotePlays(pet, landed, 8, "Life_SignSetDown"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnsweredWhileHeDanglesThereIsNothingToTidy(bool atHisFeet)
    {
        var (pet, clock, window) = Rig();
        var t0 = clock.Now;
        pet.At(t0, () => pet.Update(Status([Waiting("carry")])));
        Func<Companion, bool> stage = atHisFeet
            ? p => p.NoteAtFeet?.Beat == SignBeat.Rest && p.Clip == "Standing_Idle"
            : p => p.Clip == "Life_SignHold";
        var ready = Walk(pet, t0, t0 + 24, stage);
        Assert.NotNull(ready);
        var landed = Carried(pet, window, ready!.Value, answering: true);
        Assert.False(pet.Clip.StartsWith("Life_SignPutAway", StringComparison.Ordinal));
        Assert.False(NotePlays(pet, landed, 8, "Life_SignPutAway", "Life_SignPutAwayGround"));
        Assert.Null(pet.NoteAtFeet);
    }

    [Fact]
    public void YourCursorOnHisFurTakesTheMouseAndBesideHimItPassesThrough()
    {
        var (pet, clock, window) = Rig();
        window.Cursor = BodyPoint(pet, window);
        pet.Advance(clock.Now + 0.02);
        Assert.True(pet.WantsMouse);
        window.Cursor = OnDesk(window, new PointD(3, 3));
        pet.Advance(clock.Now + 0.04);
        Assert.False(pet.WantsMouse);
    }

    // tests/motion/main.swift homeChecks: sent home while he still falls from a drop (the tray works a moment after you
    // let go), he remembers where he lands, not a spot in mid-fall.
    [Fact]
    public void SentHomeMidFallHeRemembersWhereHeLands()
    {
        var (pet, clock, window) = Rig();
        var host = new TestHidingHost(window);
        var hiding = new Hiding(pet, host);
        var grip = OnDesk(window, new PointD(DesignSpace.PetPicture.MidX + 10, DesignSpace.PetPicture.MidY - 17));
        var start = window.Frame.Origin;
        var toss = new PointD(grip.X + 40, grip.Y + 60);
        void Drop()
        {
            pet.Act("Standing_Idle", 0, facingLeft: true);
            pet.BeginDrag(grip); pet.Drag(toss);
            Assert.True(pet.IsCarrying);
            pet.Release(toss);
        }
        Drop();
        clock.Now += 1; pet.Advance(clock.Now);
        var landed = window.Frame.Origin;                            // where that drop lands
        Assert.NotEqual(start, landed);

        clock.Now += 1;
        window.SetOrigin(start); hiding.Home = start;
        Drop();
        clock.Now += 0.1; pet.Advance(clock.Now);                    // still falling
        Assert.True(pet.IsDropping);
        hiding.GoHome();
        Assert.Equal(landed, hiding.Home);
        HidingTests.FinishTrip(pet, clock, hiding);
        hiding.CallBack();
        HidingTests.FinishTrip(pet, clock, hiding);
        Assert.Equal(landed, window.Frame.Origin);
    }

    [Fact]
    public void AHorizontalSwipeOfThirtyEightPointsSendsHimOff()
    {
        var (pet, clock, _) = Rig();
        var sides = new List<double>();
        pet.OnDismiss = sides.Add;
        pet.At(clock.Now, () => pet.Scroll(20));
        pet.At(clock.Now + 0.1, () => pet.Scroll(20));
        Assert.Equal([1.0], sides);
        pet.At(clock.Now + 1, () => pet.Scroll(-30));
        pet.At(clock.Now + 1.4, () => pet.Scroll(-30));     // too slow: the first half is forgotten
        Assert.Single(sides);
        pet.At(clock.Now + 1.5, () => pet.Scroll(-30));
        Assert.Equal([1.0, -1.0], sides);
    }
}
