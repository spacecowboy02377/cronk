using Cronk.Core.Life;
using static Cronk.Core.Tests.Life.CalmKit;

namespace Cronk.Core.Tests.Life;

/// <summary>tests/calm/main.swift:147-203: activities he sticks with, like reading.</summary>
public class ActivityTests
{
    static readonly ActivityFamily Reading = new("Read", "Calm_Read_Start",
        ["Calm_Read_Chuckle", "Calm_Read_Nod", "Calm_Read_Page"], "Calm_Read_Finish", Seated: true);

    static readonly IReadOnlyDictionary<string, double> ThreeSeconds =
        Reading.Middles.Append(Reading.Start).Append(Reading.Finish).ToDictionary(name => name, _ => 3.0);

    static ActivityRun NewRun() => new(Reading, length: 30, durations: ThreeSeconds, roll: Middle);

    [Fact] public void ActivityShape()
    {
        // He sticks with an activity: a start, middles strung together until the length is reached, a finish.
        var run = NewRun();
        var segments = new List<string>();
        while (run.Next(endEarly: false) is { } next) { segments.Add(next); if (segments.Count > 40) break; }
        Assert.True(segments[0] == Reading.Start && segments[^1] == Reading.Finish,
            $"start first, finish last ({string.Join(", ", segments)})");
        var middles = segments.Skip(1).SkipLast(1).ToList();
        // The length bounds the whole session, opening and closing included: never past Walter's minute.
        Assert.True(segments.Count * 3 <= 30 && middles.Count == 8, $"start, 8 middles and the finish fill 30 s ({middles.Count})");
        Assert.True(middles.All(Reading.Middles.Contains), "only middles between");
        Assert.False(middles.Zip(middles.Skip(1)).Any(p => p.First == p.Second), "no middle twice running");
        Assert.Null(run.Next(endEarly: false));
    }

    [Fact] public void UpcomingIsWhatPlaysNext()
    {
        // The app decodes only the next piece while this one plays (a sheet is up to 0.24 s to decode;
        // preloading the whole family stalled the first piece 0.9 s): the run picks it ahead.
        var run = NewRun();
        Assert.Equal(Reading.Start, run.Upcoming);
        int pieces = 0;
        var matched = true;
        while (run.Upcoming is { } expected)
        {
            if (run.Next(endEarly: false) != expected) { matched = false; break; }
            pieces++;
        }
        Assert.True(matched && pieces == 10, $"each piece is the one announced ({pieces})");
        Assert.True(run.Next(endEarly: false) is null && run.Upcoming is null, "nothing after the finish");
    }

    [Fact] public void ActivityEndsEarly()
    {
        // Something needs him (your cursor, an alert): the current segment ends, then the finish, then done.
        var run = NewRun();
        _ = run.Next(endEarly: false); _ = run.Next(endEarly: false); _ = run.Next(endEarly: false);
        Assert.Equal(Reading.Finish, run.Next(endEarly: true));
        Assert.Null(run.Next(endEarly: true));
        var unstarted = NewRun();
        Assert.Null(unstarted.Next(endEarly: true));   // a run that never started doesn't start
    }

    [Fact] public void FreshUntilSomethingPlays()
    {
        // Not in the Swift checks: `fresh` holds until the start has played (a seat change may still come first).
        var run = NewRun();
        Assert.True(run.Fresh);
        _ = run.Next(endEarly: false);
        Assert.False(run.Fresh);
    }

    [Fact] public void FamiliesNeedThreeMiddles()
    {
        var clips = new Dictionary<string, bool>
        {
            ["Calm_Read_Start"] = true, ["Calm_Read_Page"] = true, ["Calm_Read_Chuckle"] = true, ["Calm_Read_Nod"] = true,
            ["Calm_Read_Finish"] = true,
            ["Calm_Box_Start"] = false, ["Calm_Box_Jab"] = false, ["Calm_Box_Weave"] = false, ["Calm_Box_Finish"] = false,
        };
        var found = ActivityFamily.Families(clips);
        Assert.Equal([Reading], found);   // reading counts, boxing with two middles doesn't
        var noFinish = new Dictionary<string, bool>(clips);
        noFinish.Remove("Calm_Read_Finish");
        Assert.Empty(ActivityFamily.Families(noFinish));   // no finish, no family
    }

    [Fact] public void FamiliesSortByOrdinalNames()
    {
        // Not in the Swift checks: Swift sorts strings by code point, so capitals come before lower case.
        var clips = new Dictionary<string, bool>
        {
            ["Calm_Read_Start"] = true, ["Calm_Read_page"] = true, ["Calm_Read_Zest"] = true, ["Calm_Read_Nod"] = true,
            ["Calm_Read_Finish"] = true, ["Not_Read_Start"] = true, ["Calm_Read"] = true,
        };
        var family = Assert.Single(ActivityFamily.Families(clips));
        Assert.Equal(["Calm_Read_Nod", "Calm_Read_Zest", "Calm_Read_page"], family.Middles);
        Assert.True(family.Seated);
    }
}
