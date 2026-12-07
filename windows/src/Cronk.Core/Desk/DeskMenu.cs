using Cronk.Core.Pet;

namespace Cronk.Core.Desk;

/// <summary>What a menu line does.</summary>
public enum DeskCommand
{
    None,
    Feed,
    ToggleQuiet,
    GoHome,
    CallBack,
    Rehearse,
    PreviewSign,
    PreviewCalm,
    PreviewReading,
    Size,
    Connect,
    ConnectHermes,
    Workshop,
    Quit,
}

/// <summary>One line of his menu; an empty title is a separator. <see cref="Percent"/> is the size a Size line picks.</summary>
public sealed record MenuLine(
    string Title,
    DeskCommand Command,
    bool Enabled = true,
    bool Checked = false,
    int Percent = 0,
    IReadOnlyList<MenuLine>? Submenu = null)
{
    public static readonly MenuLine Separator = new("", DeskCommand.None, Enabled: false);

    public bool IsSeparator => Title.Length == 0;
}

/// <summary>What the menus depend on when they open.</summary>
/// <param name="Previews">Alt was held: add the previews used to review his acting.</param>
/// <param name="Offline">The session reader stopped for good.</param>
/// <param name="CanGiveBerry">A berry does something now: no request waits, he isn't catching one, his sign is settled.</param>
/// <param name="Quiet">"Quiet for an hour" is on.</param>
/// <param name="Percent">His size.</param>
/// <param name="Home">He is home, or on his way out.</param>
/// <param name="OnTrip">He is walking off or coming back.</param>
public sealed record DeskMenuState(bool Previews, bool Offline, bool CanGiveBerry, bool Quiet, int Percent, bool Home = false, bool OnTrip = false)
{
    /// <summary>The menus' state now: the berry and quiet from <paramref name="pet"/>, home and trips from <paramref name="hiding"/>.</summary>
    public static DeskMenuState For(Companion pet, Hiding hiding, bool previews, bool offline, int percent)
    {
        ArgumentNullException.ThrowIfNull(pet);
        ArgumentNullException.ThrowIfNull(hiding);
        return new(previews, offline, pet.CanGiveBerry, pet.IsQuiet, percent, Home: hiding.Snoozing, OnTrip: hiding.Crossing is not null);
    }
}

/// <summary>
/// His menus (Sources/Desktop.swift:205-305): the right-click menu on him and the tray icon's menu, which share his
/// usual lines.
/// </summary>
public static class DeskMenu
{
    /// <summary>Drop 01 of Walter's Creature Animation Workshop (Sources/Art.swift:209).</summary>
    public static readonly Uri WorkshopUrl = new("https://www.patreon.com/afterthewind/posts/drop-01-animate-176301824");

    /// <summary>
    /// His right-click menu (<c>contextMenu(previews:)</c>): only the essentials, then "Let Cronk go home". Quit lives
    /// in the tray icon's menu; with Alt held it sits here too, in case Windows hides that icon.
    /// </summary>
    public static IReadOnlyList<MenuLine> Context(DeskMenuState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var lines = Usual(state).ToList();
        lines.Add(MenuLine.Separator);
        lines.Add(GoHome(state));
        if (state.Previews) lines.Add(new MenuLine("Quit Cronk", DeskCommand.Quit));
        return lines;
    }

    /// <summary>
    /// The tray icon's menu (<c>statusItems(previews:)</c>): "Call Cronk back" while he is home, else "Let Cronk go
    /// home"; his usual lines; "Quit Cronk".
    /// </summary>
    public static IReadOnlyList<MenuLine> Tray(DeskMenuState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var first = state.Home ? new MenuLine("Call Cronk back", DeskCommand.CallBack) : GoHome(state);
        return [first, MenuLine.Separator, .. Usual(state), MenuLine.Separator, new MenuLine("Quit Cronk", DeskCommand.Quit)];
    }

    /// <summary>
    /// The lines both menus share (<c>usualItems(previews:)</c>); Alt adds the previews used to review his acting. No
    /// berry while a request waits, while he is catching one or while he shows his sign; the comeback preview only
    /// while he is out on his spot.
    /// </summary>
    public static IReadOnlyList<MenuLine> Usual(DeskMenuState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<MenuLine>();
        if (state.Offline) lines.AddRange([new MenuLine("Session reader is offline", DeskCommand.None, Enabled: false), MenuLine.Separator]);
        lines.Add(new MenuLine("Give Cronk a berry", DeskCommand.Feed, Enabled: state.CanGiveBerry));
        lines.Add(new MenuLine("Quiet for an hour", DeskCommand.ToggleQuiet, Checked: state.Quiet));
        if (state.Previews)
        {
            lines.AddRange([
                MenuLine.Separator,
                new MenuLine("Preview the alert comeback", DeskCommand.Rehearse, Enabled: !state.OnTrip && !state.Home),
                new MenuLine("Preview the sign", DeskCommand.PreviewSign),
                new MenuLine("Preview calm life", DeskCommand.PreviewCalm),
                new MenuLine("Preview reading", DeskCommand.PreviewReading),
            ]);
        }
        lines.Add(MenuLine.Separator);
        lines.Add(new MenuLine("Size", DeskCommand.None, Submenu: Settings.Sizes
            .Select(s => new MenuLine(s.Label, DeskCommand.Size, Checked: s.Percent == state.Percent, Percent: s.Percent))
            .ToList()));
        lines.Add(new MenuLine("Connect project approval alerts…", DeskCommand.Connect));
        lines.Add(new MenuLine("Connect Hermes alerts…", DeskCommand.ConnectHermes));
        lines.Add(new MenuLine("Learn to animate any creature", DeskCommand.Workshop));
        return lines;
    }

    /// <summary>"Let Cronk go home", greyed while he is still on his way back.</summary>
    private static MenuLine GoHome(DeskMenuState state) => new("Let Cronk go home", DeskCommand.GoHome, Enabled: !state.OnTrip);
}
