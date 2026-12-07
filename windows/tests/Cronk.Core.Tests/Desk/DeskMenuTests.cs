using Cronk.Core.Desk;

namespace Cronk.Core.Tests.Desk;

/// <summary>
/// Sources/Desktop.swift's menus and <c>validateMenuItem</c>, as tests/motion/main.swift <c>quietChrome</c> and
/// <c>menuBarChecks</c> pin them: his right-click menu and the tray icon's menu.
/// </summary>
public class DeskMenuTests
{
    private static readonly DeskMenuState Plain = new(Previews: false, Offline: false, CanGiveBerry: true, Quiet: false, Percent: 100);

    private static string[] Titles(IEnumerable<MenuLine> lines) => lines.Select(l => l.IsSeparator ? "-" : l.Title).ToArray();

    private static MenuLine Line(IEnumerable<MenuLine> lines, DeskCommand command) => lines.Single(l => l.Command == command);

    [Fact]
    public void HisMenuHoldsOnlyTheEssentialsThenGoingHome()
    {
        Assert.Equal(
            ["Give Cronk a berry", "Quiet for an hour", "-", "Size", "Connect project approval alerts…", "Connect Hermes alerts…",
             "Learn to animate any creature", "-", "Let Cronk go home"],
            Titles(DeskMenu.Context(Plain)));
        Assert.Equal(DeskCommand.GoHome, DeskMenu.Context(Plain)[^1].Command);
    }

    [Fact]
    public void AltAddsThePreviewsAndQuitUnderGoingHome()
    {
        var lines = DeskMenu.Context(Plain with { Previews = true });
        Assert.Equal(
            ["Give Cronk a berry", "Quiet for an hour", "-",
             "Preview the alert comeback", "Preview the sign", "Preview calm life", "Preview reading", "-", "Size"],
            Titles(lines)[..9]);
        Assert.Equal(["Let Cronk go home", "Quit Cronk"], Titles(lines)[^2..]);
        Assert.Equal(DeskCommand.Quit, lines[^1].Command);
    }

    [Fact]
    public void TheTrayMenuIsGoingHomeHisUsualLinesAndQuit()
    {
        Assert.Equal(
            ["Let Cronk go home", "-", "Give Cronk a berry", "Quiet for an hour", "-", "Size",
             "Connect project approval alerts…", "Connect Hermes alerts…", "Learn to animate any creature", "-", "Quit Cronk"],
            Titles(DeskMenu.Tray(Plain)));
        Assert.Equal(DeskCommand.Quit, DeskMenu.Tray(Plain)[^1].Command);
        var held = Titles(DeskMenu.Tray(Plain with { Previews = true }));
        Assert.Subset(held.ToHashSet(), new HashSet<string> { "Preview the alert comeback", "Preview the sign", "Preview calm life", "Preview reading" });
    }

    [Fact]
    public void HomeTheTrayCallsHimBackAndWalkingInGoingHomeIsGreyed()
    {
        var back = DeskMenu.Tray(Plain with { Home = true })[0];
        Assert.Equal(("Call Cronk back", DeskCommand.CallBack, true), (back.Title, back.Command, back.Enabled));
        var walkingIn = DeskMenu.Tray(Plain with { OnTrip = true })[0];
        Assert.Equal(("Let Cronk go home", false), (walkingIn.Title, walkingIn.Enabled));
        Assert.False(DeskMenu.Context(Plain with { OnTrip = true })[^1].Enabled);
        Assert.True(DeskMenu.Tray(Plain)[0].Enabled);
    }

    [Fact]
    public void TheComebackPreviewOnlyWorksWhileHeIsOutOnHisSpot()
    {
        Assert.True(Line(DeskMenu.Context(Plain with { Previews = true }), DeskCommand.Rehearse).Enabled);
        Assert.False(Line(DeskMenu.Context(Plain with { Previews = true, Home = true }), DeskCommand.Rehearse).Enabled);
        Assert.False(Line(DeskMenu.Tray(Plain with { Previews = true, OnTrip = true }), DeskCommand.Rehearse).Enabled);
    }

    [Fact]
    public void AnOfflineReaderIsSaidFirstAndCannotBeClicked()
    {
        foreach (var lines in new[] { DeskMenu.Context(Plain with { Offline = true }), DeskMenu.Usual(Plain with { Offline = true }) })
        {
            Assert.Equal("Session reader is offline", lines[0].Title);
            Assert.False(lines[0].Enabled);
            Assert.Equal(DeskCommand.None, lines[0].Command);
            Assert.True(lines[1].IsSeparator);
            Assert.Equal("Give Cronk a berry", lines[2].Title);
        }
    }

    [Fact]
    public void TheBerryLineIsGreyedWhenABerryWouldDoNothing()
    {
        Assert.True(Line(DeskMenu.Context(Plain), DeskCommand.Feed).Enabled);
        Assert.False(Line(DeskMenu.Context(Plain with { CanGiveBerry = false }), DeskCommand.Feed).Enabled);
        Assert.False(Line(DeskMenu.Tray(Plain with { CanGiveBerry = false }), DeskCommand.Feed).Enabled);
    }

    [Fact]
    public void QuietAndTheSizeShowTheirState()
    {
        Assert.False(Line(DeskMenu.Usual(Plain), DeskCommand.ToggleQuiet).Checked);
        Assert.True(Line(DeskMenu.Usual(Plain with { Quiet = true }), DeskCommand.ToggleQuiet).Checked);
        var size = DeskMenu.Usual(Plain with { Percent = 150 }).Single(l => l.Title == "Size");
        Assert.Equal(DeskCommand.None, size.Command);
        Assert.Equal(["Pocket · 70%", "Classic · 100%", "Chonky · 150%"], size.Submenu!.Select(l => l.Title));
        Assert.Equal([70, 100, 150], size.Submenu!.Select(l => l.Percent));
        Assert.All(size.Submenu!, l => Assert.Equal(DeskCommand.Size, l.Command));
        Assert.Equal([false, false, true], size.Submenu!.Select(l => l.Checked));
    }

    [Fact]
    public void EachLineSaysWhatItDoes()
    {
        var commands = DeskMenu.Tray(Plain with { Previews = true }).Where(l => !l.IsSeparator).Select(l => l.Command);
        Assert.Equal(
            [DeskCommand.GoHome, DeskCommand.Feed, DeskCommand.ToggleQuiet, DeskCommand.Rehearse, DeskCommand.PreviewSign,
             DeskCommand.PreviewCalm, DeskCommand.PreviewReading, DeskCommand.None, DeskCommand.Connect, DeskCommand.ConnectHermes, DeskCommand.Workshop,
             DeskCommand.Quit],
            commands);
    }

    [Fact]
    public void TheWorkshopLinkIsDropOneOnPatreon() =>
        Assert.Equal("https://www.patreon.com/afterthewind/posts/drop-01-animate-176301824", DeskMenu.WorkshopUrl.AbsoluteUri);
}
