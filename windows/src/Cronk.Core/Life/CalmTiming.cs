namespace Cronk.Core.Life;

/// <summary>
/// The rhythm of Croco's calm life, in seconds (Sources/CalmLife.swift:3-28). Each range is drawn from afresh
/// every time, so no two stretches of his day run alike. Tuned by feel with Walter; this is the one place.
/// </summary>
public sealed record CalmTiming
{
    /// <summary>A small quiet routine.</summary>
    public ClosedRange Fidget { get; init; } = new(15, 40);                // Sources/CalmLife.swift:6

    /// <summary>A bigger routine, or an activity.</summary>
    public ClosedRange Moment { get; init; } = new(120, 300);              // Sources/CalmLife.swift:7

    /// <summary>The same while a coding session is busy.</summary>
    public ClosedRange MomentWorking { get; init; } = new(240, 480);       // Sources/CalmLife.swift:8

    /// <summary>Calm time between naps.</summary>
    public ClosedRange NapEvery { get; init; } = new(360, 720);            // Sources/CalmLife.swift:9

    /// <summary>A nap, unless your cursor wakes him.</summary>
    public ClosedRange NapLength { get; init; } = new(60, 180);            // Sources/CalmLife.swift:10

    /// <summary>No keyboard or mouse input for this long: he sleeps.</summary>
    public double Away { get; init; } = 300;                               // Sources/CalmLife.swift:11

    /// <summary>Quiet after your cursor leaves him.</summary>
    public double Settle { get; init; } = 5;                               // Sources/CalmLife.swift:12

    /// <summary>A session of an activity (Walter: not over a minute).</summary>
    public ClosedRange Activity { get; init; } = new(30, 60);              // Sources/CalmLife.swift:13

    /// <summary>One bigger moment in three is an activity.</summary>
    public int ActivityEvery { get; init; } = 3;                           // Sources/CalmLife.swift:14

    public static CalmTiming Live { get; } = new();                        // Sources/CalmLife.swift:15

    /// <summary>"Preview calm life": his whole day at six times speed.</summary>
    public static CalmTiming Preview { get; } = Live.Sped(6);              // Sources/CalmLife.swift:17

    /// <summary>
    /// His rhythm sped up; <see cref="Away"/> stays, since it's about you, not his day (watching the preview
    /// without touching the mouse mustn't put him to sleep). A session plays its clips at normal speed, so
    /// <see cref="Activity"/> stays too.
    /// </summary>
    public CalmTiming Sped(double factor)
    {
        ClosedRange F(ClosedRange r) => new(r.LowerBound / factor, r.UpperBound / factor);
        return this with
        {
            Fidget = F(Fidget), Moment = F(Moment), MomentWorking = F(MomentWorking),
            NapEvery = F(NapEvery), NapLength = F(NapLength), Settle = Settle / factor,
        };
    }
}
