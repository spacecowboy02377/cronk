namespace Cronk.Core.Tests;

/// <summary>The repo's checked-in art: found by walking up from the test binaries to art/clips.json.</summary>
internal static class RepoArt
{
    public static string Folder { get; } = Find();

    public static string Root => Path.GetDirectoryName(Folder)!;

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var art = Path.Combine(dir.FullName, "art");
            if (File.Exists(Path.Combine(art, "clips.json"))) return art;
        }
        throw new DirectoryNotFoundException($"No art/clips.json above {AppContext.BaseDirectory}");
    }
}
