using Cronk.Core.Art;
using Cronk.Core.Life;

namespace Cronk.Core.Tests.Life;

/// <summary>
/// The shuffle deck of his routines: tests/motion/main.swift:62-87 (<c>repertoireGroups</c>) and the deck half
/// of <c>routineChecks</c> (main.swift:88-125), over the repo's clips.json.
/// </summary>
public class IdleRepertoireTests
{
    static readonly IReadOnlyDictionary<string, ClipInfo> Clips = ClipManifest.Load(RepoArt.Folder);

    /// <summary>Every baked routine that isn't alert acting or an activity piece (main.swift:91).</summary>
    static readonly IReadOnlyDictionary<string, ClipInfo> Catalog = Clips
        .Where(c => c.Value.Routine is { } r && r.Family is not ("Sign" or "Activity"))
        .ToDictionary(c => c.Key, c => c.Value);

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
    [InlineData(6)] [InlineData(7)] [InlineData(8)] [InlineData(9)] [InlineData(10)]
    public void RepertoireGroups(int seed)
    {
        // Calm life picks fidgets from the quiet families and bigger moments from the lively ones;
        // while you work, a moment is the calmest kind (Explore) 3 times in 4. The Swift rolls real
        // dice; here each seed pins them.
        var deck = new IdleRepertoire(Clips, random: new Random(seed));
        List<string> Picks(IReadOnlySet<string> families, bool busy = false)
        {
            var picked = new List<string>();
            for (var i = 0; i < 40; i++)
            {
                if (deck.Next(busy, seated: false, families) is not { } name) continue;
                deck.Started(name);
                picked.Add(name);
            }
            return picked;
        }
        string Family(string name) => deck.Routines[name].Family;
        Assert.All(Picks(CalmGroup.Fidget), name => Assert.Contains(Family(name), new[] { "Quiet", "Grooming" }));
        Assert.All(Picks(CalmGroup.Moment), name => Assert.Contains(Family(name), new[] { "Exercise", "Explore", "Berry play" }));
        Assert.True(Picks(CalmGroup.Moment, busy: true).Count(name => Family(name) == "Explore") >= 24);
    }

    [Fact] public void CalmLifeClipsAreNeverShuffledIn()
    {
        // Baseline variants and activity segments are calm life's own clips, never shuffled in as routines.
        var clips = new Dictionary<string, ClipInfo>(Clips);
        var hello = Clips["Life_Hello"];
        foreach (var kind in new[] { "Baseline", "Activity" })
        {
            var name = $"Calm_{kind}_Test";
            clips[name] = hello with { Name = name, Routine = hello.Routine! with { Family = kind } };
        }
        var calmDeck = new IdleRepertoire(clips);
        Assert.False(calmDeck.Routines.ContainsKey("Calm_Baseline_Test"));
        Assert.False(calmDeck.Routines.ContainsKey("Calm_Activity_Test"));
    }

    [Fact] public void ReadingRetiresTheChinRest()
    {
        // Reading sessions replace the old 7 s "Fall asleep reading" fidget, once reading is baked.
        Assert.False(new IdleRepertoire(Clips).Routines.ContainsKey("Life_ChinRest"));
        var unread = Clips.Where(c => !c.Key.StartsWith("Calm_Read_", StringComparison.Ordinal)).ToDictionary();
        Assert.True(new IdleRepertoire(unread).Routines.ContainsKey("Life_ChinRest"));
    }

    [Fact] public void OlderTakesStandInUntilTheirRoutinesAreBaked()
    {
        // Not in the Swift checks: IdleLife.swift:25-30 deals the older belly pat and scent check while
        // the Life_ versions are missing.
        var older = Clips.Where(c => c.Key is not ("Life_BellyPat" or "Life_ScentCheck")).ToDictionary();
        var routines = new IdleRepertoire(older).Routines;
        Assert.Equal(new RoutineInfo("Pat his belly", "Quiet", Seated: true), routines["Seated_Belly_Pat"]);
        Assert.Equal(new RoutineInfo("Sniff the air", "Explore", Seated: false), routines["Scent_Check"]);
        Assert.False(new IdleRepertoire(Clips).Routines.ContainsKey("Seated_Belly_Pat"));
        Assert.False(new IdleRepertoire(Clips).Routines.ContainsKey("Scent_Check"));
    }

    [Fact] public void EveryBakedRoutineIsDealtExceptOneAnActivityReplaced()
    {
        Assert.Equal(26, Catalog.Count);
        var deck = new IdleRepertoire(Clips, new InMemoryRepertoireMemory());
        Assert.Equal(Catalog.Keys.Except(CalmGroup.ReplacedBy.Keys).Order(StringComparer.Ordinal),
            deck.Routines.Keys.Order(StringComparer.Ordinal));
    }

    [Fact] public void AnUpgradeKeepsWhatAUserMidShuffleStillOwes()
    {
        // A user mid-shuffle still owes the same two performances after an upgrade; a retired one is dropped.
        var memory = new InMemoryRepertoireMemory();
        var oldNames = Catalog.Keys.Except(["Life_BellyPat", "Life_ScentCheck"]).Union(["Seated_Belly_Pat", "Scent_Check"]).ToList();
        memory.Save(new RepertoireMemory(oldNames, ["Scent_Check", "Life_Hello", "Life_ChinRest"], ["Seated_Belly_Pat"]));
        var upgraded = new IdleRepertoire(Clips, memory, new Random(3));
        var first = upgraded.Next(busy: false, seated: false)!;
        upgraded.Started(first);
        var second = upgraded.Next(busy: false, seated: true)!;
        Assert.Equal(new HashSet<string> { "Life_ScentCheck", "Life_Hello" }, new HashSet<string> { first, second });
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void ThreeShuffleRoundsAcrossRestarts(int seed)
    {
        // Every routine once a round, never one of the last six, even when he restarts mid-round.
        var memory = new InMemoryRepertoireMemory();
        var random = new Random(seed);
        var deck = new IdleRepertoire(Clips, memory, random);
        var count = deck.Routines.Count;
        var history = new List<string>();
        for (var round = 0; round < 3; round++)
        {
            var unique = new HashSet<string>();
            for (var draw = 0; draw < count; draw++)
            {
                if (draw == 7) deck = new IdleRepertoire(Clips, memory, random);
                var name = deck.Next(busy: round == 1, seated: draw % 2 == 0)!;
                Assert.True(unique.Add(name) && !history.TakeLast(6).Contains(name), $"round {round}, draw {draw}: {name}");
                history.Add(name);
                deck.Started(name);
            }
        }
    }

    [Fact] public void StartedRemembersTheDeck()
    {
        // Not in the Swift checks: what started() writes (IdleLife.swift:95-101), in the memory's own terms.
        var memory = new InMemoryRepertoireMemory();
        var deck = new IdleRepertoire(Clips, memory);
        deck.Started("Not_A_Routine");
        Assert.Null(memory.Load());
        deck.Started("Life_Hello");
        var saved = memory.Load()!;
        Assert.Equal(deck.Routines.Keys.Order(StringComparer.Ordinal), saved.Catalog);
        Assert.DoesNotContain("Life_Hello", saved.Remaining);
        Assert.Equal(deck.Routines.Count - 1, saved.Remaining.Count);
        Assert.Equal(["Life_Hello"], saved.Recent);
        foreach (var name in deck.Routines.Keys.Order(StringComparer.Ordinal).Take(7)) deck.Started(name);
        Assert.Equal(6, memory.Load()!.Recent.Count);   // only the last six are kept
    }

    [Fact] public void AnEmptyFamilyHasNothingToDeal()
    {
        var deck = new IdleRepertoire(Clips);
        Assert.Null(deck.Next(busy: false, seated: false, families: new HashSet<string> { "Nope" }));
    }
}
