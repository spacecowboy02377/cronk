using Cronk.Core.Art;

namespace Cronk.Core.Tests;

public class FramesFileTests
{
    [Fact] public void RoundTripsFrames()
    {
        var frames = Enumerable.Range(0, 3).Select(i => Enumerable.Repeat((byte)(i * 40), 2 * 2 * 4).ToArray()).ToList();
        var path = Path.Combine(TestTemp.Folder("frames-"), "clip.frames");
        using (var file = File.Create(path)) FramesFile.Write(file, frames);
        var read = FramesFile.Open(path, side: 2);
        Assert.Equal(3, read.Count);
        Assert.Equal(frames[2], read.Frame(2));
    }

    [Fact] public void AWrongSizeIsCorrupt()
    {
        var path = Path.Combine(TestTemp.Folder("frames-"), "clip.frames");
        using (var file = File.Create(path)) FramesFile.Write(file, [new byte[5]]);
        Assert.Throws<InvalidDataException>(() => FramesFile.Open(path, side: 2).Frame(0));
    }

    [Fact] public void ATruncatedFileIsCorrupt()
    {
        var path = Path.Combine(TestTemp.Folder("frames-"), "clip.frames");
        using (var file = File.Create(path)) FramesFile.Write(file, [new byte[16], new byte[16]]);
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes[..^4]);
        Assert.Throws<InvalidDataException>(() => FramesFile.Open(path, side: 2));
    }
}
