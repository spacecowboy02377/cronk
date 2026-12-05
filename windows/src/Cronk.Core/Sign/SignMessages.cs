using System.Globalization;

namespace Cronk.Core.Sign;

/// <summary>
/// Everything Croco writes on his board, in his voice: lowercase, short, a doodled heart. Each phrase is at most
/// 12 characters so it reads at Classic size. Sources/SignMessages.swift:5
/// </summary>
public static class SignMessages
{
    public static IReadOnlyList<string> Approval { get; } = ["need ur OK!", "ur OK pls!", "OK? pls!"];   // Sources/SignMessages.swift:6
    public static IReadOnlyList<string> Question { get; } = ["a question!", "u there?", "quick q!"];     // Sources/SignMessages.swift:7
    public static IReadOnlyList<string> Done { get; } = ["done! ♥", "all done! ♥", "ta-da! ♥"];          // Sources/SignMessages.swift:8
    public const string March = "HELLOOO";                                                               // Sources/SignMessages.swift:9
    public const string Berries = "MORE BERRY!";                                                         // Sources/SignMessages.swift:10
    private const double ProjectSeconds = 3;                                                             // Sources/SignMessages.swift:37, 43

    public static string Count(int n) => $"{n.ToString(CultureInfo.InvariantCulture)} need u!";        // Sources/SignMessages.swift:11

    /// <summary>Every fixed phrase, for the readability check.</summary>
    public static IReadOnlyList<string> Authored => [.. Approval, .. Question, .. Done, March, Berries, Count(9), Count(12)];

    /// <summary>The main line for a new alert run. It stays the same while the run lasts. Swift's <c>main(for:pick:)</c>.</summary>
    public static string Main(AlertSummary alert, VariantPicker pick)
    {
        if (alert.Count > 1) return Count(alert.Count);
        var pool = alert.Kind == AlertKind.Approval ? Approval : Question;
        return pool[pick.Next(alert.Kind == AlertKind.Approval ? "approval" : "question", count: pool.Count)];
    }

    public static string Finished(VariantPicker pick) => Done[pick.Next("done", count: Done.Count)];

    /// <summary>
    /// The protest sign keeps the note's own words until the clip's text-swap frame (the note's back is to you
    /// then), and reads HELLOOO from there on.
    /// </summary>
    public static string Marching(int frame, int swap, string before) => frame < swap ? before : March;

    /// <summary>The run's main line once a beat has played: after the march the note keeps reading HELLOOO.</summary>
    public static string Run(SignBeat after, string main) => after == SignBeat.March ? March : main;

    /// <summary>The small line: the project, rotating every 3 s when several are waiting.</summary>
    public static string? Project(AlertSummary alert, double now) =>
        alert.Projects.Count == 0 ? null : alert.Projects[ProjectIndex(alert, now)];

    /// <summary>The source of the project <see cref="Project"/> shows: the small line's fallback.</summary>
    public static string? Source(AlertSummary alert, double now)
    {
        if (alert.Projects.Count == 0) return null;
        var i = ProjectIndex(alert, now);
        return i < alert.Sources.Count ? alert.Sources[i] : null;
    }

    /// <summary><c>Int(max(0,now)/3)%alert.projects.count</c>, with Swift's 64-bit Int.</summary>
    private static int ProjectIndex(AlertSummary alert, double now) =>
        (int)((long)(Math.Max(0, now) / ProjectSeconds) % alert.Projects.Count);
}

/// <summary>
/// Picks a variant without repeating the previous pick for the same key. Sources/SignMessages.swift:49
/// A class rather than Swift's struct: it owns a dictionary, and the one picker is shared by reference, so
/// <c>SignMessages.Main(alert, picker)</c> advances it as Swift's <c>pick: &amp;picker</c> does.
/// </summary>
public sealed class VariantPicker(ulong seed)
{
    private SplitMix64 random = new(seed);
    private readonly Dictionary<string, int> last = new(StringComparer.Ordinal);

    public int Next(string key, int count)
    {
        if (count <= 1) return 0;
        var choice = (int)(random.Next() % (ulong)count);
        if (last.TryGetValue(key, out var previous) && choice == previous)
            choice = (choice + 1 + (int)(random.Next() % (ulong)(count - 1))) % count;
        last[key] = choice;
        return choice;
    }
}
