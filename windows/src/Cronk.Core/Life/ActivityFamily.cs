namespace Cronk.Core.Life;

/// <summary>
/// An activity he sticks with, like reading (Sources/CalmLife.swift:113-134): a start, middles he strings
/// together, a finish. Every boundary shares one pose, so any middle can follow the start or another middle.
/// </summary>
public sealed record ActivityFamily(string Name, string Start, IReadOnlyList<string> Middles, string Finish, bool Seated)
{
    private const string Prefix = "Calm";            // Sources/CalmLife.swift:124
    private const int MinimumMiddles = 3;            // Sources/CalmLife.swift:130

    /// <summary>
    /// The families among clips of family "Activity" (name → seated), named <c>Calm_&lt;Name&gt;_Start</c>,
    /// <c>Calm_&lt;Name&gt;_&lt;Middle&gt;</c> and <c>Calm_&lt;Name&gt;_Finish</c>. A family needs at least three
    /// middles to count. Sorted by name, middles too, by code point as Swift sorts strings.
    /// </summary>
    public static IReadOnlyList<ActivityFamily> Families(IReadOnlyDictionary<string, bool> activityClips)
    {
        ArgumentNullException.ThrowIfNull(activityClips);
        var parts = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var clip in activityClips.Keys)
        {
            var pieces = SplitLikeSwift(clip, '_', maxSplits: 2);
            if (pieces.Count != 3 || pieces[0] != Prefix) continue;
            if (!parts.TryGetValue(pieces[1], out var list)) parts[pieces[1]] = list = [];
            list.Add(pieces[2]);
        }
        var families = new List<ActivityFamily>();
        foreach (var name in parts.Keys.Order(StringComparer.Ordinal))
        {
            string start = $"Calm_{name}_Start", finish = $"Calm_{name}_Finish";
            var middles = parts[name].Where(p => p != "Start" && p != "Finish").Order(StringComparer.Ordinal)
                .Select(p => $"Calm_{name}_{p}").ToArray();
            if (!activityClips.TryGetValue(start, out var seated) || !activityClips.ContainsKey(finish) || middles.Length < MinimumMiddles)
                continue;
            families.Add(new ActivityFamily(name, start, middles, finish, seated));
        }
        return families;
    }

    /// <summary>Swift's <c>split(separator:maxSplits:)</c>: empty pieces are dropped and don't count as splits.</summary>
    private static List<string> SplitLikeSwift(string text, char separator, int maxSplits)
    {
        var pieces = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length && pieces.Count < maxSplits; i++)
        {
            if (text[i] != separator) continue;
            if (i > start) pieces.Add(text[start..i]);
            start = i + 1;
        }
        if (start < text.Length) pieces.Add(text[start..]);
        return pieces;
    }

    /// <summary>Swift's synthesized equality: the middles compare by content.</summary>
    public bool Equals(ActivityFamily? other) =>
        other is not null && Name == other.Name && Start == other.Start && Finish == other.Finish &&
        Seated == other.Seated && Middles.SequenceEqual(other.Middles);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Name);
        hash.Add(Start);
        hash.Add(Finish);
        hash.Add(Seated);
        foreach (var middle in Middles) hash.Add(middle);
        return hash.ToHashCode();
    }
}
