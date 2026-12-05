using Cronk.Core.Art;
using SkiaSharp;

namespace Cronk.Pack;

/// <summary>
/// Turns the repo's art into what the Windows app reads: every clip without a routine becomes a
/// Deflate <c>.frames</c> file; routine sheets, clips.json, LICENSE and the props, grip, sign and fx
/// folders are copied as they are; the fonts beside art/ go beside the output.
/// </summary>
public static class Packer
{
    private static readonly string[] Folders = ["props", "grip", "sign", "fx"];
    private static readonly string[] Files = [ClipManifest.FileName, "LICENSE"];

    public static void Pack(string artFolder, string outFolder)
    {
        var clips = ClipManifest.Load(artFolder);
        Directory.CreateDirectory(outFolder);
        Parallel.ForEach(clips.Values, clip =>
        {
            var sheet = Path.Combine(artFolder, clip.Name + ".webp");
            if (clip.Routine is not null) CopyIfNewer(sheet, Path.Combine(outFolder, clip.Name + ".webp"));
            else PackClip(sheet, clip, Path.Combine(outFolder, clip.Name + ".frames"));
        });
        foreach (var file in Files)
            CopyIfNewer(Path.Combine(artFolder, file), Path.Combine(outFolder, file));
        foreach (var folder in Folders)
            CopyFolder(Path.Combine(artFolder, folder), Path.Combine(outFolder, folder));
        var fonts = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(artFolder))!, "fonts");
        CopyFolder(fonts, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outFolder))!, "fonts"));
    }

    private static void PackClip(string sheetPath, ClipInfo clip, string output)
    {
        if (!File.Exists(sheetPath)) throw new ArtMissingException(sheetPath);
        if (IsFresh(sheetPath, output)) return;
        using var sheet = SKBitmap.Decode(sheetPath)
            ?? throw new InvalidDataException($"{sheetPath} can't be decoded");
        var tiles = SheetSlicer.Tiles(sheet, clip.Side, clip.Columns, clip.Frames).ToList();
        var temp = output + ".tmp";
        using (var file = File.Create(temp)) FramesFile.Write(file, tiles);
        File.Move(temp, output, overwrite: true);
    }

    private static void CopyFolder(string from, string to)
    {
        if (!Directory.Exists(from)) throw new ArtMissingException(from);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            CopyIfNewer(file, Path.Combine(to, Path.GetRelativePath(from, file)));
    }

    private static void CopyIfNewer(string from, string to)
    {
        if (!File.Exists(from)) throw new ArtMissingException(from);
        if (IsFresh(from, to)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, overwrite: true);
    }

    /// <summary>The output exists and is at least as new as its source (a re-pack skips it).</summary>
    private static bool IsFresh(string source, string output) =>
        File.Exists(output) && File.GetLastWriteTimeUtc(output) >= File.GetLastWriteTimeUtc(source);
}
