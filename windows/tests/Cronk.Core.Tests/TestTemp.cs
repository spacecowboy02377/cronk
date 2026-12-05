namespace Cronk.Core.Tests;

/// <summary>
/// Scratch folders for one test run, all under one <c>%TEMP%\cronk-tests-*</c> root that is deleted when the run
/// ends, so thousands of runs don't leave thousands of folders behind.
/// </summary>
internal static class TestTemp
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var root = Directory.CreateTempSubdirectory("cronk-tests-").FullName;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Delete(root);
        return root;
    });

    /// <summary>A new empty folder whose name starts with <paramref name="prefix"/>.</summary>
    public static string Folder(string prefix = "t-") =>
        Directory.CreateDirectory(Path.Combine(Root.Value, prefix + Guid.NewGuid().ToString("N")[..12])).FullName;

    private static void Delete(string root)
    {
        try { Directory.Delete(root, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Couldn't remove the test folder {root}: {e.Message}");
        }
    }
}
