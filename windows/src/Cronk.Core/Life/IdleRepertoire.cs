using System.Collections.Frozen;
using System.Collections.Immutable;
using Cronk.Core.Art;

namespace Cronk.Core.Life;

/// <summary>
/// The shuffle deck of his routines (Sources/IdleLife.swift:12-102). The remaining takes survive restarts
/// through <see cref="IRepertoireMemory"/>. Only a take that actually starts leaves the deck.
/// </summary>
public sealed class IdleRepertoire
{
    /// <summary>
    /// Sign clips are alert acting driven by the sign ladder; baseline variants and activity segments are calm
    /// life's own clips. None of them are idle picks.
    /// </summary>
    private static readonly FrozenSet<string> NotIdle =
        new[] { "Sign", "Baseline", "Activity" }.ToFrozenSet(StringComparer.Ordinal);       // Sources/IdleLife.swift:23

    /// <summary>Older takes, and the routines that took over from them once baked.</summary>
    private static readonly FrozenDictionary<string, string> Replacements = new Dictionary<string, string>
    {
        ["Seated_Belly_Pat"] = "Life_BellyPat", ["Scent_Check"] = "Life_ScentCheck",       // Sources/IdleLife.swift:33
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenSet<string> CalmFamilies =
        new[] { "Grooming", "Quiet" }.ToFrozenSet(StringComparer.Ordinal);                  // Sources/IdleLife.swift:77

    private const int RecentKept = 6;                                                          // Sources/IdleLife.swift:99

    private readonly IRepertoireMemory? _memory;
    private readonly Random _random;
    private ImmutableHashSet<string> _remaining;
    private ImmutableList<string> _recent;

    /// <param name="clips">Every clip in clips.json.</param>
    /// <param name="memory">Where the deck survives restarts; null keeps it for this run only.</param>
    /// <param name="random">The dice for the busy, seat and final picks; defaults to <see cref="Random.Shared"/>.</param>
    public IdleRepertoire(IReadOnlyDictionary<string, ClipInfo> clips, IRepertoireMemory? memory = null, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(clips);
        var routines = clips
            .Where(c => c.Value.Routine is { } routine && !NotIdle.Contains(routine.Family))
            .Where(c => !CalmGroup.ReplacedBy.TryGetValue(c.Key, out var replacement) || !clips.ContainsKey(replacement))
            .ToDictionary(c => c.Key, c => c.Value.Routine!, StringComparer.Ordinal);
        if (!routines.ContainsKey("Life_BellyPat") && clips.ContainsKey("Seated_Belly_Pat"))
            routines["Seated_Belly_Pat"] = new RoutineInfo("Pat his belly", "Quiet", Seated: true);      // Sources/IdleLife.swift:26
        if (!routines.ContainsKey("Life_ScentCheck") && clips.ContainsKey("Scent_Check"))
            routines["Scent_Check"] = new RoutineInfo("Sniff the air", "Explore", Seated: false);       // Sources/IdleLife.swift:29
        Routines = routines.ToFrozenDictionary(StringComparer.Ordinal);
        _memory = memory;
        _random = random ?? Random.Shared;

        var saved = memory?.Load();
        IEnumerable<string> Remembered(IReadOnlyList<string>? names) => (names ?? []).Select(old =>
            Replacements.TryGetValue(old, out var renamed) && routines.ContainsKey(renamed) ? renamed : old);
        var previous = Remembered(saved?.Catalog).ToHashSet(StringComparer.Ordinal);
        var newNames = Routines.Keys.Where(name => !previous.Contains(name));
        _remaining = Remembered(saved?.Remaining).Where(Routines.ContainsKey).Concat(newNames)
            .ToImmutableHashSet(StringComparer.Ordinal);
        _recent = Remembered(saved?.Recent).Where(Routines.ContainsKey).ToImmutableList();
    }

    public IReadOnlyDictionary<string, RoutineInfo> Routines { get; }

    /// <summary>The next take from any family.</summary>
    public string? Next(bool busy, bool seated) =>
        Next(busy, seated, Routines.Values.Select(r => r.Family).ToHashSet(StringComparer.Ordinal));

    /// <summary>
    /// The next take from these families: the shuffle deck, varied in family and pose. While you work he keeps to
    /// the calm ones 3 times in 4 (Grooming and Quiet, or among bigger moments Explore, the calmest of them).
    /// Null when no routine is in these families.
    /// </summary>
    public string? Next(bool busy, bool seated, IReadOnlySet<string> families)
    {
        ArgumentNullException.ThrowIfNull(families);
        var group = Routines.Where(r => families.Contains(r.Value.Family)).Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        var dealt = group.Where(_remaining.Contains).ToList();
        IReadOnlyList<string> available = dealt.Count == 0 ? [.. group] : dealt;
        if (available.Count == 0) return null;
        var fresh = available.Where(name => !_recent.Contains(name)).ToList();
        var choices = fresh.Count == 0 ? available : fresh;
        // He spends more time on quiet occupations during a turn, even after a calm one: this comes before
        // family variety, which then varies within the calm picks. Every take still gets a turn.
        if (busy && _random.Next(4) != 0)                                                      // Sources/IdleLife.swift:76
        {
            var calm = choices.Where(name => CalmFamilies.Contains(Routines[name].Family)).ToList();
            var explore = choices.Where(name => Routines[name].Family == "Explore").ToList();
            if (calm.Count > 0) choices = calm; else if (explore.Count > 0) choices = explore;
        }
        if (_recent.Count > 0)
        {
            var family = Routines[_recent[^1]].Family;
            choices = Prefer(choices, name => Routines[name].Family != family);
        }
        var lastPoses = _recent.TakeLast(2).Select(Silhouette).ToHashSet(StringComparer.Ordinal);
        choices = Prefer(choices, name => !lastPoses.Contains(Silhouette(name)));
        if (_random.Next(2) == 0) choices = Prefer(choices, name => Routines[name].Seated == seated);   // Bool.random()
        // Swift picks from a Set; an ordinal order makes the pick depend on the dice alone.
        var ordered = choices.Order(StringComparer.Ordinal).ToList();
        return ordered[_random.Next(ordered.Count)];
    }

    /// <summary>A take started: it leaves the deck (dealt afresh once empty) and joins the recent ones.</summary>
    public void Started(string name)
    {
        if (!Routines.ContainsKey(name)) return;
        if (_remaining.IsEmpty) _remaining = Routines.Keys.ToImmutableHashSet(StringComparer.Ordinal);
        _remaining = _remaining.Remove(name);
        _recent = _recent.Add(name).TakeLast(RecentKept).ToImmutableList();
        _memory?.Save(new RepertoireMemory(
            Routines.Keys.Order(StringComparer.Ordinal).ToArray(),
            _remaining.Order(StringComparer.Ordinal).ToArray(),
            _recent.ToArray()));
    }

    /// <summary>The choices that pass, unless none do.</summary>
    private static IReadOnlyList<string> Prefer(IReadOnlyList<string> choices, Func<string, bool> passes)
    {
        var preferred = choices.Where(passes).ToList();
        return preferred.Count > 0 ? preferred : choices;
    }

    /// <summary>
    /// Different activities can still look alike from across the desk. Their main pose spaces them out within
    /// the existing shuffle (Sources/IdleLife.swift:45-58).
    /// </summary>
    private string Silhouette(string name) => name switch
    {
        "Life_PawWash" or "Life_SnoutWipe" or "Life_CheekScratch" or "Life_Yawn" => "paws by face",
        "Life_ChinRest" or "Life_ToeCheck" or "Life_BellyPat" or "Seated_Belly_Pat" => "looking down",
        "Life_Patrol" or "Life_Tiptoe" or "Life_TailChase" => "walking",
        "Life_TippyToes" or "Life_Flamingo" or "Life_NoseBalance" => "balancing",
        "Life_FloorDetective" or "Life_Backpedal" or "Life_DustOff" => "on the floor",
        "Life_ArmCircles" or "Life_Hiccups" => "airborne",
        "Life_SkyToss" or "Life_WallBall" or "Life_Dribble" => "throwing",
        _ => Routines.TryGetValue(name, out var routine) && routine.Seated ? "sitting" : "standing",
    };
}
