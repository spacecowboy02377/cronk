using System.Buffers.Binary;
using System.IO.Compression;
using Cronk.Core.Art;
using Cronk.Core.Motion;

namespace Cronk.Core.Tests.Motion;

/// <summary>The carry maps in art/grip, read straight from the repo (raw Deflate, as on the Mac).</summary>
public class GripDataTests
{
    private static readonly IReadOnlyDictionary<string, ClipInfo> Clips = ClipManifest.Load(RepoArt.Folder);
    private static readonly CarryArt Art = new(Clips, RepoArt.Folder, (_, _) => null);
    private static readonly string[] HeldTracks =
        ["Held_Yield", "Held_Breathe", "Held_Paw_L", "Held_Paw_R", "Held_Tail",
         "Release_Quick", "Release_Body", "Release_Left", "Release_Right", "Release_Tail", "Desk_Recover"];

    private static int TriangleCount => File.ReadAllBytes(Path.Combine(Art.GripFolder, "triangles.bin")).Length / 6;

    [Fact] public void EveryClipsMaterialAndPickFramesInflate()
    {
        var triangles = TriangleCount;
        foreach (var clip in Clips.Values)
        {
            var materials = GripAtlas.Open(Path.Combine(Art.GripFolder, clip.Name + ".grip"), clip.Frames);
            var picks = GripAtlas.Open(Path.Combine(Art.GripFolder, clip.Name + ".pick"), clip.Frames);
            Assert.True(materials is not null && picks is not null, clip.Name);
            for (var i = 0; i < clip.Frames; i++)
            {
                Assert.Equal(GripAtlas.MaskBytes, materials.Frame(i)?.Length);
                var pick = picks.Frame(i) ?? throw new Xunit.Sdk.XunitException($"{clip.Name}.pick frame {i}");
                for (var p = 0; p < pick.Length; p += 4)
                    if (pick[p] + 256 * pick[p + 1] >= triangles) Assert.Fail($"{clip.Name}.pick frame {i} names a face past the mesh");
            }
            Assert.Null(materials.Frame(-1));
            Assert.Null(materials.Frame(clip.Frames));
        }
    }

    [Fact] public void EveryHeldTrackLoadsOnTheSameMesh()
    {
        var yield = HeldTrack.Load("Held_Yield", Art)!;
        foreach (var name in HeldTracks)
        {
            var track = HeldTrack.Load(name, Art);
            Assert.NotNull(track);
            Assert.Equal((name, Clips[name].Frames, yield.VertexCount), (track.Name, track.Count, track.VertexCount));
            Assert.NotNull(track.Picks);
            // Every take but the landing carries a follow map for the head turn (48 × 48 × 3).
            if (name == "Desk_Recover") Assert.Null(track.Head);       // the landing has none
            else
                for (var i = 0; i < track.Count; i++) Assert.Equal(48 * 48 * 3, track.Head!.Frame(i, 48 * 48 * 3)?.Length);
        }
        Assert.Equal(6066, yield.VertexCount);
    }

    [Fact] public void TrianglesAndSupportsDescribeThatMesh()
    {
        var vertexCount = HeldTrack.Load("Held_Yield", Art)!.VertexCount;
        var triangles = File.ReadAllBytes(Path.Combine(Art.GripFolder, "triangles.bin"));
        for (var i = 0; i < triangles.Length; i += 2)
            Assert.InRange(BinaryPrimitives.ReadUInt16LittleEndian(triangles.AsSpan(i)), 0, vertexCount - 1);
        var supports = File.ReadAllBytes(Path.Combine(Art.GripFolder, "supports.bin"));
        Assert.Equal(TriangleCount, supports.Length);
        Assert.All(supports, part => Assert.InRange(part, 0, 3));   // body, left paw, right paw, tail
    }

    [Fact] public void ATrackNeedsItsClipItsMapsAndAWholeMesh()
    {
        Assert.Null(HeldTrack.Load("No_Such_Clip", Art));
        Assert.Null(HeldTrack.Load("Desk_Idle", Art));                 // no .vertices: not a held take
    }

    private static byte[] Atlas(params byte[][] frames)
    {
        using var output = new MemoryStream();
        var payloads = frames.Select(frame =>
        {
            using var buffer = new MemoryStream();
            using (var deflate = new DeflateStream(buffer, CompressionLevel.Optimal, leaveOpen: true)) deflate.Write(frame);
            return buffer.ToArray();
        }).ToList();
        var offset = (frames.Length + 1) * 4;
        Span<byte> word = stackalloc byte[4];
        foreach (var length in payloads.Select(p => p.Length).Prepend(0))
        {
            offset += length;
            BinaryPrimitives.WriteUInt32LittleEndian(word, (uint)offset);
            output.Write(word);
        }
        foreach (var payload in payloads) output.Write(payload);
        return output.ToArray();
    }

    [Fact] public void AnAtlasFrameMustInflateToTheWholeMap()
    {
        var atlas = GripAtlas.Create(Atlas([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], [7, 7]), 2)!;
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], atlas.Frame(0, 10));
        Assert.Null(atlas.Frame(0, 11));                                       // too short for the map
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9], atlas.Frame(0, 9));          // like compression_decode_buffer, a longer stream fills the map
        Assert.Equal([7, 7], atlas.Frame(1, 2));
        Assert.Null(atlas.Frame(2, 2));
    }

    [Fact] public void ACorruptAtlasGivesNoFrames()
    {
        Assert.Null(GripAtlas.Create(new byte[11], 2));                         // shorter than its offsets
        Assert.Null(GripAtlas.Create(null, 1));
        var inside = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(inside, 4);                    // frame 0 starts inside the offsets
        BinaryPrimitives.WriteUInt32LittleEndian(inside.AsSpan(4), 12);
        Assert.Null(GripAtlas.Create(inside, 1)!.Frame(0, 4));
        var past = Atlas([1, 2, 3]);
        BinaryPrimitives.WriteUInt32LittleEndian(past.AsSpan(4), (uint)past.Length + 1);  // runs past the file
        Assert.Null(GripAtlas.Create(past, 1)!.Frame(0, 3));
        var garbage = Atlas([1, 2, 3]);
        garbage.AsSpan(8).Fill(0xff);                                           // not Deflate
        Assert.Null(GripAtlas.Create(garbage, 1)!.Frame(0, 3));
    }
}
