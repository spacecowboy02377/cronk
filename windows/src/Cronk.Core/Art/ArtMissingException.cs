namespace Cronk.Core.Art;

/// <summary>His art folder (or its clips.json) isn't where the app looked.</summary>
public sealed class ArtMissingException(string path)
    : Exception($"Cronk can't find his art at {path}")
{
    public string Path { get; } = path;
}
