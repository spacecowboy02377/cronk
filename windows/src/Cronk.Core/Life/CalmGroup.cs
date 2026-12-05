using System.Collections.Frozen;

namespace Cronk.Core.Life;

/// <summary>
/// The routine families calm life draws from (Sources/IdleLife.swift:3-10): small quiet fidgets, and the
/// livelier bigger moments.
/// </summary>
public static class CalmGroup
{
    public static readonly IReadOnlySet<string> Fidget =
        new[] { "Quiet", "Grooming" }.ToFrozenSet(StringComparer.Ordinal);                     // Sources/IdleLife.swift:5

    public static readonly IReadOnlySet<string> Moment =
        new[] { "Exercise", "Explore", "Berry play" }.ToFrozenSet(StringComparer.Ordinal);     // Sources/IdleLife.swift:6

    /// <summary>
    /// An activity retires the routine it replaces once its clips are baked: reading sessions take over from
    /// the 7 s "Fall asleep reading" fidget.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ReplacedBy =
        new Dictionary<string, string> { ["Life_ChinRest"] = "Calm_Read_Start" }               // Sources/IdleLife.swift:9
            .ToFrozenDictionary(StringComparer.Ordinal);
}
