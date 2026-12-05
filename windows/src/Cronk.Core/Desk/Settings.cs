using System.Text.Json;
using Cronk.Core.Life;

namespace Cronk.Core.Desk;

/// <summary>
/// What survives a restart (the Mac's UserDefaults): his size, where he sits and his routine deck
/// (<c>idleRepertoire</c>). Going home isn't kept: every launch brings him out. A <c>BestStreak</c> left by the old
/// berry toss is ignored.
/// </summary>
public sealed record Settings(int SizePercent = 100, PointD? Perch = null, RepertoireMemory? Repertoire = null)
{
    /// <summary>The sizes the menu offers (Sources/Desktop.swift, <c>sizes</c>).</summary>
    public static readonly IReadOnlyList<(int Percent, string Label)> Sizes =
        [(70, "Pocket · 70%"), (100, "Classic · 100%"), (150, "Chonky · 150%")];

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cronk", "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>A missing or unreadable file gives the defaults; an unknown size becomes Classic.</summary>
    public static Settings Load(string path)
    {
        Settings? loaded;
        try
        {
            if (!File.Exists(path)) return new Settings();
            loaded = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new Settings();
        }
        if (loaded is null) return new Settings();
        return Sizes.Any(s => s.Percent == loaded.SizePercent) ? loaded : loaded with { SizePercent = 100 };
    }

    /// <summary>Writes atomically: a temp file beside it, then a replacing move.</summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }
}
