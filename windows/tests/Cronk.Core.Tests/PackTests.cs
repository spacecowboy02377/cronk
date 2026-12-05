using Cronk.Core.Art;
using Cronk.Pack;
using System.Security.Cryptography;
using System.Text;
using SkiaSharp;

namespace Cronk.Core.Tests;

/// <summary>
/// Packs the repo's art for every test that needs Windows-readable frames, into one folder per checkout under
/// %TEMP%\cronk-test-art that later runs reuse: the packer skips what is already up to date, and a named mutex
/// keeps two test runs from packing the same folder at once.
/// </summary>
public sealed class PackedArt
{
    public PackedArt()
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(RepoArt.Folder))))[..12];
        Folder = Path.Combine(Path.GetTempPath(), "cronk-test-art", key, "art");
        using var mutex = new Mutex(false, "cronk-test-art-" + key);
        try { mutex.WaitOne(); }
        catch (AbandonedMutexException) { }   // a run that died mid-pack: the packer redoes what it left
        try { Packer.Pack(RepoArt.Folder, Folder); }
        finally { mutex.ReleaseMutex(); }
    }

    public string Folder { get; }

    public byte[] Frame(string clip, int index)
    {
        var info = ClipManifest.Load(RepoArt.Folder)[clip];
        return FramesFile.Open(Path.Combine(Folder, clip + ".frames"), info.Side).Frame(index);
    }
}

[CollectionDefinition(nameof(PackedArt))]
public sealed class PackedArtCollection : ICollectionFixture<PackedArt>;

[Collection(nameof(PackedArt))]
public class PackTests(PackedArt packed)
{
    [Fact] public void DeskIdleSurvivesPacking()
    {
        var idle = ClipManifest.Load(RepoArt.Folder)["Desk_Idle"];
        var frames = FramesFile.Open(Path.Combine(packed.Folder, "Desk_Idle.frames"), idle.Side);
        Assert.Equal(idle.Frames, frames.Count);
        using var sheet = SKBitmap.Decode(Path.Combine(RepoArt.Folder, "Desk_Idle.webp"));
        Assert.Equal(SheetSlicer.Tiles(sheet, idle.Side, idle.Columns, idle.Frames).ElementAt(7), frames.Frame(7));
        Assert.True(File.Exists(Path.Combine(packed.Folder, "Calm_Read_Start.webp")));
    }

    [Fact] public void EveryPlainClipIsPackedAndTheRestIsCopied()
    {
        Assert.Equal(38, Directory.GetFiles(packed.Folder, "*.frames").Length);
        foreach (var file in new[] { "clips.json", "LICENSE", "props/index.json", "sign/glyphs.svg", "fx/poof.json", "grip/Desk_Idle.grip" })
            Assert.True(File.Exists(Path.Combine(packed.Folder, file)), file);
        Assert.True(File.Exists(Path.Combine(packed.Folder, "..", "fonts", "relief-singleline", "ReliefSingleLineSVG-Regular.svg")));
    }

    [Fact] public void TilesArePremultipliedRgba()
    {
        using var sheet = new SKBitmap(new SKImageInfo(4, 2, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        sheet.SetPixel(2, 0, new SKColor(200, 100, 0, 128));   // tile 1, top-left
        var tile = SheetSlicer.Tiles(sheet, side: 2, columns: 2, frames: 2).ElementAt(1);
        Assert.Equal(new byte[] { 100, 50, 0, 128 }, tile[..4]);
    }
}
