using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cronk.Core.Art;

/// <summary>One clip from art/clips.json (Sources/Art.swift, <c>Clip</c>).</summary>
public sealed record ClipInfo(string Name, int Frames, int Fps, int Side, int Columns, RoutineInfo? Routine)
{
    /// <summary>Per frame, his lip as (x, y) in 0..1 of the picture, y up (berry clips).</summary>
    public IReadOnlyList<double[]>? Mouth { get; init; }

    /// <summary>The frame he bites on (berry clips).</summary>
    public int? Bite { get; init; }

    public double Duration => (double)Frames / Fps;
}

/// <summary>A calm-life, activity or sign routine (Sources/Art.swift, <c>IdleRoutine</c>).</summary>
public sealed record RoutineInfo(string Title, string Family, bool Seated)
{
    /// <summary>Per frame, hand-prop sockets (0..1 of the picture, y up).</summary>
    public IReadOnlyList<double[]>? Sockets { get; init; }

    /// <summary>Per frame, how far he has walked, in picture widths.</summary>
    public IReadOnlyList<double>? Travel { get; init; }

    /// <summary>Per frame, accent marks (sweat, sparkles…) or, on sign clips, the poof's row.</summary>
    public IReadOnlyList<double[]>? Accent { get; init; }

    /// <summary>Per frame, the rim of a berry he plays with.</summary>
    public IReadOnlyList<double[][]>? BerryRim { get; init; }

    /// <summary>Sign clips: per frame, the board's front corners TL, TR, BR, BL (0..1, y up).</summary>
    public IReadOnlyList<double[]>? Board { get; init; }

    /// <summary>Sign clips: frame ranges where his handwriting is revealed, as [start, end, part].</summary>
    public IReadOnlyList<int[]>? Ink { get; init; }

    /// <summary>Source beat of each rendered sample. Older sheets have one sample per beat.</summary>
    public IReadOnlyList<double>? Beats { get; init; }

    /// <summary>The source beat a rendered frame shows (Sources/Art.swift, <c>beat(at:)</c>).</summary>
    public double BeatAt(int frame)
    {
        if (Beats is not { Count: > 0 } beats) return frame;
        return beats[Math.Clamp(frame, 0, beats.Count - 1)];
    }

    /// <summary>The rendered sample nearest a source beat; a tie keeps the later one (Sources/Art.swift, <c>sample(at:)</c>).</summary>
    public int SampleAt(int beat)
    {
        if (Beats is not { Count: > 0 } beats) return beat;
        int lo = 0, hi = beats.Count - 1;
        double target = beat;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (beats[mid] < target) lo = mid + 1; else hi = mid;
        }
        return lo > 0 && Math.Abs(beats[lo - 1] - target) < Math.Abs(beats[lo] - target) ? lo - 1 : lo;
    }

    /// <summary>How far he has walked at a frame, in design points (Sources/Art.swift, <c>offset</c>).</summary>
    public double Offset(int frame, double width, bool mirrored)
    {
        if (Travel is not { } travel || frame < 0 || frame >= travel.Count) return 0;
        return width * travel[frame] * (mirrored ? -1 : 1);
    }
}

public static class ClipManifest
{
    public const string FileName = "clips.json";

    public static IReadOnlyDictionary<string, ClipInfo> Load(string artFolder)
    {
        var path = Path.Combine(artFolder, FileName);
        if (!File.Exists(path)) throw new ArtMissingException(artFolder);
        Dictionary<string, ClipJson>? raw;
        try
        {
            using var stream = File.OpenRead(path);
            raw = JsonSerializer.Deserialize<Dictionary<string, ClipJson>>(stream);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"Cronk's clip list is corrupt at {path}: {e.Message}", e);
        }
        if (raw is null) throw new InvalidDataException($"Cronk's clip list is empty at {path}");
        return raw.ToDictionary(p => p.Key, p => p.Value.ToInfo(p.Key, path));
    }

    private sealed record RoutineJson(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("family")] string? Family,
        [property: JsonPropertyName("seated")] bool Seated,
        [property: JsonPropertyName("sockets")] double[][]? Sockets,
        [property: JsonPropertyName("travel")] double[]? Travel,
        [property: JsonPropertyName("accent")] double[][]? Accent,
        [property: JsonPropertyName("berryRim")] double[][][]? BerryRim,
        [property: JsonPropertyName("board")] double[][]? Board,
        [property: JsonPropertyName("ink")] double[][]? Ink,
        [property: JsonPropertyName("beats")] double[]? Beats);

    private sealed record ClipJson(
        [property: JsonPropertyName("frames")] int Frames,
        [property: JsonPropertyName("fps")] int Fps,
        [property: JsonPropertyName("side")] int Side,
        [property: JsonPropertyName("columns")] int Columns,
        [property: JsonPropertyName("mouth")] double[][]? Mouth,
        [property: JsonPropertyName("bite")] int? Bite,
        [property: JsonPropertyName("routine")] RoutineJson? Routine)
    {
        public ClipInfo ToInfo(string name, string path)
        {
            if (Frames <= 0 || Fps <= 0 || Side <= 0 || Columns <= 0)
                throw new InvalidDataException($"Clip {name} has no frames, fps, side or columns in {path}");
            var routine = Routine is null ? null
                : new RoutineInfo(Routine.Title ?? name, Routine.Family ?? "", Routine.Seated)
                {
                    Sockets = Routine.Sockets,
                    Travel = Routine.Travel,
                    Accent = Routine.Accent,
                    BerryRim = Routine.BerryRim,
                    Board = Routine.Board,
                    // Swift decodes 56.0 as an Int; System.Text.Json won't, so ink is read as numbers and rounded.
                    Ink = Routine.Ink?.Select(row => row.Select(v => (int)Math.Round(v)).ToArray()).ToArray(),
                    Beats = Routine.Beats,
                };
            return new ClipInfo(name, Frames, Fps, Side, Columns, routine) { Mouth = Mouth, Bite = Bite };
        }
    }
}
