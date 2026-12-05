using Cronk.Core.Desk;
using Cronk.Core.Pet;
using static Cronk.Core.Tests.Pet.PetKit;

namespace Cronk.Core.Tests.Pet;

/// <summary>
/// A desk for his trips: one 1920 × 1080 screen (desk coordinates, y up), the window's visibility recorded. Its frame is
/// <see cref="Window"/>'s, so a pet given that window and these trips sees one window, as PetWindow is both.
/// </summary>
internal sealed class TestHidingHost(TestWindow window) : IHidingHost
{
    public TestHidingHost(RectD frame) : this(new TestWindow(frame)) { }

    public TestWindow Window { get; } = window;
    public RectD Frame => Window.Frame;
    public bool Visible { get; private set; } = true;
    public List<bool> Shown { get; } = [];
    public RectD Screen { get; set; } = TestWindow.Screen;
    public double Scale => Frame.Width / DesignSpace.Design.Width;

    public void SetOrigin(PointD origin) => Window.SetOrigin(origin);
    public void Show(bool visible) { Visible = visible; Shown.Add(visible); }
    public RectD ScreenAt(PointD point) => Screen;

    public PointD VisibleOrigin(RectD frame) =>
        new(Math.Clamp(frame.MinX, Screen.MinX, Screen.MaxX - frame.Width),
            Math.Clamp(frame.MinY, Screen.MinY, Screen.MaxY - frame.Height));

    public bool OnScreen => Frame.MinX >= Screen.MinX && Frame.MaxX <= Screen.MaxX && Frame.MinY >= Screen.MinY && Frame.MaxY <= Screen.MaxY;
}

/// <summary>
/// tests/motion/main.swift's swipe and alert return, <c>homeChecks</c> and the going-home half of <c>menuBarChecks</c>, and
/// Desktop.swift's rehearsal and screen changes.
/// </summary>
public class HidingTests
{
    private static (Companion Pet, TestClock Clock, TestHidingHost Host, Hiding Hiding) Rig()
    {
        var (pet, clock) = Fresh();
        var host = new TestHidingHost(new RectD(1600, -1075, 244, 224));
        return (pet, clock, host, new Hiding(pet, host));
    }

    /// <summary>A pet whose window is the trips' window, with a berry desk.</summary>
    private static (Companion Pet, TestClock Clock, TestHidingHost Host, Hiding Hiding, TestBerryDesk Desk) DeskRig(PointD origin)
    {
        var (pet, clock, host, hiding) = Rig();
        var desk = new TestBerryDesk();
        pet.Window = host.Window; pet.BerryDesk = desk;
        host.SetOrigin(origin); hiding.Home = origin;
        return (pet, clock, host, hiding, desk);
    }

    /// <summary>Ends the trip under way (the exit or the comeback) as if its time had run out.</summary>
    internal static void FinishTrip(Companion pet, TestClock clock, Hiding hiding)
    {
        clock.Now += hiding.Crossing!.Length + 0.01;
        pet.Advance(clock.Now);
    }

    /// <summary>Real time passing: the clock and his display frames together.</summary>
    private static void Run(Companion pet, TestClock clock, double seconds, Func<bool>? until = null)
    {
        for (var end = clock.Now + seconds; clock.Now < end;)
        {
            clock.Now += 1.0 / 60;
            pet.Advance(clock.Now);
            if (until?.Invoke() == true) return;
        }
    }

    [Fact]
    public void ASwipeHidesHimAReplyLeavesHimAwayAndANewRequestBringsHimBackToHisPerch()
    {
        var (pet, clock, host, hiding) = Rig();
        var perch = host.Frame.Origin;
        var a = Waiting("A");
        pet.Update(Status([a]));
        pet.Scroll(30); pet.Scroll(38);                 // a two-finger swipe right, 68 pt
        Assert.True(hiding.Snoozing);
        Run(pet, clock, 0.3);
        Assert.Equal("Swipe_Away", pet.Clip);
        Assert.False(pet.Mirrored);                     // off the right edge, facing right
        Run(pet, clock, 1.8);
        Assert.False(host.Visible); Assert.True(pet.Away); Assert.Null(hiding.Crossing);

        pet.Update(Status([a], "reply"));
        Assert.True(hiding.Snoozing); Assert.False(host.Visible);
        pet.Update(Status([a, Waiting("B")]));
        Assert.True(hiding.Crossing?.Entering);
        Assert.True(host.Visible);
        Run(pet, clock, 0.2);
        Assert.Equal("Alert_Dash", pet.Clip);
        Assert.True(pet.Mirrored);                      // running in from the right, facing left

        Run(pet, clock, 3.1);
        Assert.False(hiding.Snoozing); Assert.Null(hiding.Crossing);
        Assert.Equal(perch, host.Frame.Origin);
        Assert.False(pet.Travelling); Assert.False(pet.Away);
        Assert.StartsWith("Life_Sign", pet.Clip, StringComparison.Ordinal);   // the waiting request gets its sign
    }

    [Fact]
    public void ASmallOrSlowScrollIsNotASwipe()
    {
        var (pet, clock, host, hiding) = Rig();
        pet.Scroll(20); pet.Scroll(15);                 // 35 pt: not yet
        Assert.False(hiding.Snoozing);
        clock.Now += 0.3;                               // a pause: the distance starts again
        pet.Scroll(30);
        Assert.False(hiding.Snoozing);
        clock.Now += 0.3;
        pet.Scroll(-40);                                // a quick swipe left
        Assert.True(hiding.Snoozing);
        Run(pet, clock, 0.5);
        Assert.True(host.Frame.X < 1600);
    }

    [Fact]
    public void ThePreviewGoesOutByTheNearerEdgeAndComesStraightBack()
    {
        var (pet, clock, host, hiding) = Rig();
        var perch = host.Frame.Origin;
        hiding.Rehearse();
        Assert.True(hiding.PreviewReturn);
        Run(pet, clock, 0.3);
        Assert.True(host.Frame.X > perch.X);            // right of centre: out the right edge
        Run(pet, clock, 1.9, until: () => hiding.Crossing?.Entering == true);
        Assert.Equal([false, true], host.Shown);
        Run(pet, clock, 3.1);
        Assert.Equal(perch, host.Frame.Origin);
        Assert.False(hiding.PreviewReturn); Assert.False(hiding.Snoozing);
        Assert.Equal("Standing_Idle", pet.Clip);

        var (left, lClock, lHost, lHiding) = Rig();
        lHost.SetOrigin(new PointD(20, -1075));
        lHiding.Rehearse();
        Run(left, lClock, 0.5);
        Assert.True(lHost.Frame.X < 20);
        Assert.True(left.Mirrored);                     // out the left edge, facing left
    }

    // "Let Cronk go home" is the one way away: he leaves by the nearest edge and takes any berry with him. "Call Cronk
    // back" while he is still walking off brings him back once he is out of sight, and opening Cronk.exe again while he is
    // home calls him back too.
    [Fact]
    public void GoingHomeTakesTheNearestEdgeAndCallingBackMidExitBringsHimStraightBack()
    {
        var spot = new PointD(TestWindow.Screen.MinX + 40, TestWindow.Screen.MinY + 5);
        var (pet, clock, host, hiding, desk) = DeskRig(spot);
        pet.Act("Standing_Idle", 0, facingLeft: true);
        pet.GiveBerry(new PointD(300, -300));
        Assert.True(pet.Feeding);
        pet.Advance(clock.Now + 0.3);
        Assert.True(desk.IsShowing);

        hiding.GoHome();
        Assert.True(hiding.Snoozing); Assert.False(hiding.Crossing!.Entering);
        Assert.Equal(-1, hiding.Crossing.Sign);                       // the left edge is nearer
        Assert.False(pet.Feeding); Assert.False(desk.IsShowing);
        var trip = hiding.Crossing;
        hiding.GoHome();                                               // pressed again on his way out: nothing new
        Assert.Same(trip, hiding.Crossing);
        hiding.CallBack();
        Assert.False(hiding.Crossing!.Entering);                       // he doesn't turn mid-exit...
        FinishTrip(pet, clock, hiding);
        Assert.True(hiding.Crossing?.Entering);                        // ...he comes straight back
        Assert.False(hiding.Snoozing); Assert.True(host.Visible);
        FinishTrip(pet, clock, hiding);
        Assert.Null(hiding.Crossing); Assert.Equal(spot, host.Frame.Origin);

        hiding.GoHome(); FinishTrip(pet, clock, hiding);
        Assert.False(host.Visible); Assert.True(hiding.Snoozing); Assert.Null(hiding.Crossing);
        hiding.CallBack();                                             // Cronk.exe opened again
        Assert.True(hiding.Crossing?.Entering);
        FinishTrip(pet, clock, hiding);
        Assert.Null(hiding.Crossing); Assert.False(hiding.Snoozing); Assert.Equal(spot, host.Frame.Origin);

        hiding.CallBack();                                             // out on his spot: nothing changes
        Assert.Null(hiding.Crossing); Assert.False(hiding.Snoozing);
        hiding.GoHome(); hiding.CallBack();
        Assert.False(hiding.Crossing!.Entering); Assert.True(hiding.PreviewReturn);
        FinishTrip(pet, clock, hiding);
        Assert.True(hiding.Crossing?.Entering);
        FinishTrip(pet, clock, hiding);
        Assert.False(hiding.PreviewReturn);
    }

    // A display change while he walks off after "Call Cronk back" still brings him back; one that cuts his comeback short
    // leaves no call behind, so the next time he goes home he stays. The comeback preview starts nothing while he is home.
    [Fact]
    public void ADisplayChangeKeepsACallButACutComebackLeavesNone()
    {
        var spot = new PointD(TestWindow.Screen.MinX + 40, TestWindow.Screen.MinY + 5);
        var (pet, clock, host, hiding, _) = DeskRig(spot);
        hiding.GoHome(); hiding.CallBack(); hiding.ScreensChanged();
        Assert.True(hiding.Crossing?.Entering);
        FinishTrip(pet, clock, hiding);
        Assert.Null(hiding.Crossing); Assert.False(hiding.Snoozing); Assert.False(hiding.PreviewReturn);

        hiding.GoHome(); hiding.CallBack(); FinishTrip(pet, clock, hiding);
        Assert.True(hiding.Crossing?.Entering);
        hiding.ScreensChanged();
        Assert.Null(hiding.Crossing); Assert.False(hiding.PreviewReturn); Assert.Equal(spot, host.Frame.Origin);
        hiding.GoHome(); FinishTrip(pet, clock, hiding);
        Assert.True(hiding.Snoozing); Assert.Null(hiding.Crossing);

        hiding.Rehearse();
        Assert.False(hiding.PreviewReturn); Assert.Null(hiding.Crossing);
        hiding.CallBack(); FinishTrip(pet, clock, hiding);
        Assert.False(hiding.Snoozing); Assert.Null(hiding.Crossing);
    }

    // The tray's first line follows his trips: going home while he is out, Call Cronk back once he is home, greyed while
    // he walks back. The berry line follows a waiting request.
    [Fact]
    public void TheMenusSeeWhereHeIs()
    {
        var spot = new PointD(TestWindow.Screen.MinX + 40, TestWindow.Screen.MinY + 5);
        var (pet, clock, _, hiding, _) = DeskRig(spot);
        DeskMenuState State() => DeskMenuState.For(pet, hiding, previews: false, offline: false, percent: 100);
        Assert.Equal((false, false, true), (State().Home, State().OnTrip, State().CanGiveBerry));
        Assert.Equal(("Let Cronk go home", true), (DeskMenu.Tray(State())[0].Title, DeskMenu.Tray(State())[0].Enabled));
        hiding.GoHome();
        Assert.Equal((true, true), (State().Home, State().OnTrip));
        FinishTrip(pet, clock, hiding);
        Assert.Equal((true, false), (State().Home, State().OnTrip));
        Assert.Equal("Call Cronk back", DeskMenu.Tray(State())[0].Title);
        hiding.CallBack();
        Assert.Equal((false, true), (State().Home, State().OnTrip));
        Assert.Equal(("Let Cronk go home", false), (DeskMenu.Tray(State())[0].Title, DeskMenu.Tray(State())[0].Enabled));
        FinishTrip(pet, clock, hiding);
        Assert.True(DeskMenu.Tray(State())[0].Enabled);
        pet.Update(Status([Waiting("menu")]));
        Assert.False(State().CanGiveBerry);
        pet.ToggleQuiet();
        Assert.True(State().Quiet);
    }

    // Resized while he is home, he still comes back fully on screen, even from a perch flush against the right edge.
    [Fact]
    public void ResizedWhileHomeHeComesBackFullyOnScreen()
    {
        var flush = new PointD(TestWindow.Screen.MaxX - 244, TestWindow.Screen.MinY + 5);
        var (pet, clock, host, hiding, _) = DeskRig(flush);
        hiding.GoHome(); FinishTrip(pet, clock, hiding);
        host.Window.SetFrame(host.Frame with { Width = 366, Height = 336 });   // Chonky, picked from the tray
        hiding.CallBack(); FinishTrip(pet, clock, hiding);
        Assert.True(host.OnScreen);
        Assert.Equal(host.Frame.Origin, hiding.Home);
    }

    // A screen change while he is out on his spot keeps him on screen, and a berry in flight re-aims where he now stands.
    [Fact]
    public void AScreenChangeOnHisSpotKeepsTheBerryComing()
    {
        var (pet, clock, host, hiding, desk) = DeskRig(new PointD(1600, -1075));
        pet.Act("Standing_Idle", 0, facingLeft: true);
        pet.GiveBerry(new PointD(100, -500));
        pet.Advance(clock.Now + 0.3);
        var before = desk.Centre;
        host.Screen = new RectD(0, -900, 1440, 900);                  // the big screen went
        hiding.ScreensChanged();
        Assert.True(host.OnScreen);
        Assert.True(pet.Feeding); Assert.True(desk.IsShowing);
        Assert.NotEqual(before, desk.Centre);                          // re-aimed at where he is now
        Assert.NotNull(Walk(pet, clock.Now + 0.3, clock.Now + 3, p => p.Catches == 1));
    }

    [Fact]
    public void ScreensChangingMidTripEndItWhereHeBelongs()
    {
        var (back, bClock, bHost, bHiding) = Rig();
        var perch = bHost.Frame.Origin;
        bHiding.Dismiss(1);
        Run(back, bClock, 2.2);
        bHiding.ComeBack();
        Run(back, bClock, 0.4);
        bHiding.ScreensChanged();
        Assert.Null(bHiding.Crossing); Assert.False(bHiding.Snoozing);
        Assert.Equal(perch, bHost.Frame.Origin);
        Assert.Equal("Standing_Idle", back.Clip);

        var (gone, gClock, gHost, gHiding) = Rig();
        gHiding.Dismiss(-1);
        Run(gone, gClock, 0.3);
        gHost.Screen = new RectD(0, -900, 1440, 900);   // the big screen went: home is now off the desk
        gHiding.ScreensChanged();
        Assert.True(gHiding.Snoozing); Assert.Null(gHiding.Crossing);
        Assert.False(gHost.Visible); Assert.True(gone.Away);
        Assert.Equal(new PointD(1440 - 244, -900), gHiding.Home);
        gHiding.ComeBack();
        Run(gone, gClock, 3.2);
        Assert.Equal(gHiding.Home, gHost.Frame.Origin);
    }
}
