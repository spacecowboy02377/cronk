using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace Cronk.Core.Motion;

/// <summary>
/// Per-frame 48 × 48 maps in one file (Sources/BellyDrag.swift:7-30): <c>Frames + 1</c> little-endian uint32
/// absolute offsets, then each frame's raw Deflate payload. .grip holds the material (arm, leg, tail, belly),
/// .pick the mesh face and barycentric under each cell, .follow the head turn (3 bytes a cell).
/// </summary>
public sealed class GripAtlas
{
    /// <summary>Bytes in a 4-channel map (Sources/BellyDrag.swift:5, <c>maskBytes</c>).</summary>
    public const int MaskBytes = DragWarp.CrocoMask * DragWarp.CrocoMask * 4;

    private readonly byte[] _data;

    private GripAtlas(byte[] data, int frames)
    {
        _data = data;
        Frames = frames;
    }

    public int Frames { get; }

    /// <summary>An atlas over a file's bytes, or null when they can't hold the offsets (Sources/BellyDrag.swift:11-15).</summary>
    public static GripAtlas? Create(byte[]? data, int frames) =>
        data is not null && frames >= 0 && data.Length >= (frames + 1) * 4 ? new GripAtlas(data, frames) : null;

    /// <summary>Reads an atlas file, or null if it is missing, unreadable or too short.</summary>
    public static GripAtlas? Open(string path, int frames)
    {
        try { return Create(File.ReadAllBytes(path), frames); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Inflates frame <paramref name="index"/> into a map of <paramref name="bytes"/> bytes, or null if the
    /// index is out of range, the offsets are bad, or the payload is corrupt or too short. Like the Mac's
    /// compression_decode_buffer, a payload longer than the map fills it (Sources/BellyDrag.swift:16-29).
    /// </summary>
    public byte[]? Frame(int index, int bytes = MaskBytes)
    {
        if (index < 0 || index >= Frames) return null;
        long a = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(index * 4));
        long b = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan((index + 1) * 4));
        if (a < (Frames + 1) * 4L || b <= a || b > _data.Length) return null;
        var pixels = new byte[bytes];
        try
        {
            using var deflate = new DeflateStream(new MemoryStream(_data, (int)a, (int)(b - a), writable: false), CompressionMode.Decompress);
            var read = 0;
            while (read < bytes)
            {
                var n = deflate.Read(pixels, read, bytes - read);
                if (n == 0) break;
                read += n;
            }
            return read == bytes ? pixels : null;
        }
        catch (InvalidDataException) { return null; }
    }
}

/// <summary>
/// A held take's mesh and maps (Sources/BellyDrag.swift:32-53): per frame, every vertex as a little-endian
/// int16 pair in units of 1/16384 of the picture, from <c>name.vertices</c> (a uint32 vertex count, then the
/// frames); its material, pick and follow atlases.
/// </summary>
public sealed class HeldTrack
{
    private HeldTrack(string name, int count, byte[] vertices, int vertexCount, GripAtlas materials, GripAtlas? picks, GripAtlas? head)
    {
        Name = name; Count = count; Vertices = vertices; VertexCount = vertexCount;
        Materials = materials; Picks = picks; Head = head;
    }

    public string Name { get; }
    public int Count { get; }
    public int VertexCount { get; }
    public GripAtlas Materials { get; }
    public GripAtlas? Picks { get; }
    /// <summary>The follow maps for the head turn (3 bytes a cell), if the take has them.</summary>
    public GripAtlas? Head { get; }
    internal byte[] Vertices { get; }

    /// <summary>Loads a take from the art's grip folder, or null if its clip, maps or mesh are missing or don't agree.</summary>
    public static HeldTrack? Load(string name, CarryArt art)
    {
        if (!art.Clips.TryGetValue(name, out var clip) || clip.Frames <= 0) return null;
        var count = clip.Frames;
        if (GripAtlas.Create(art.GripFile(name + ".grip"), count) is not { } materials) return null;
        if (art.GripFile(name + ".vertices") is not { Length: >= 4 } vertices) return null;
        long vc = BinaryPrimitives.ReadUInt32LittleEndian(vertices);
        if (vc <= 0 || vc > 65535 || vertices.Length != 4 + count * vc * 4) return null;   // Sources/BellyDrag.swift:47
        return new HeldTrack(name, count, vertices, (int)vc, materials,
                             GripAtlas.Create(art.GripFile(name + ".pick"), count),
                             GripAtlas.Create(art.GripFile(name + ".follow"), count));
    }

    internal int Offset(int frame) => 4 + frame * VertexCount * 4;

    /// <summary>A frame's vertices as int16 pairs, for the warp's match.</summary>
    internal ReadOnlyMemory<byte> FrameVertices(int frame) => Vertices.AsMemory(Offset(frame), VertexCount * 4);

    /// <summary>Vertex <paramref name="index"/> at <paramref name="frame"/>, in picture units (x right, y down).</summary>
    public PointD Vertex(int frame, int index)
    {
        var k = Offset(frame) + index * 4;
        return new PointD(BinaryPrimitives.ReadInt16LittleEndian(Vertices.AsSpan(k)) / 16384.0,
                          BinaryPrimitives.ReadInt16LittleEndian(Vertices.AsSpan(k + 2)) / 16384.0);
    }

    internal static ReadOnlySpan<short> Shorts(ReadOnlyMemory<byte> bytes) => MemoryMarshal.Cast<byte, short>(bytes.Span);
}

/// <summary>
/// Where the pinch lands on the held mesh (Sources/BellyDrag.swift:55-86): the face under it in the picked-up
/// frame's pick map, its barycentric weights, and what is left over within the map's cell.
/// </summary>
internal sealed class GripContact
{
    private const int MaskSide = DragWarp.CrocoMask;

    private GripContact(int face, int[] vertices, double[] barycentric, PointD remainder)
    {
        Face = face; Vertices = vertices; Barycentric = barycentric; Remainder = remainder;
    }

    public int Face { get; }
    public int[] Vertices { get; }
    public double[] Barycentric { get; }
    public PointD Remainder { get; }

    public static GripContact? Create(PointD pin, byte[] picks, byte[] triangles, int vertexCount)
    {
        var x = Math.Min(MaskSide - 1, Math.Max(0, (int)(pin.X * MaskSide)));
        var y = Math.Min(MaskSide - 1, Math.Max(0, (int)(pin.Y * MaskSide)));
        var at = 4 * (y * MaskSide + x);
        var face = picks[at] + 256 * picks[at + 1];
        if (6 * (face + 1) > triangles.Length) return null;                                   // Sources/BellyDrag.swift:66
        var vertices = Enumerable.Range(0, 3).Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(triangles.AsSpan(6 * face + 2 * i))).ToArray();
        if (!vertices.All(v => v < vertexCount)) return null;
        double u = picks[at + 2] / 255.0, v = picks[at + 3] / 255.0;
        return new GripContact(face, vertices, [1 - u - v, u, v],
                               new PointD(pin.X - (x + 0.5) / MaskSide, pin.Y - (y + 0.5) / MaskSide));
    }

    /// <summary>The pinch on <paramref name="track"/> at <paramref name="frame"/> (Sources/BellyDrag.swift:75-85).</summary>
    public PointD Location(HeldTrack track, int frame)
    {
        double px = Remainder.X, py = Remainder.Y;
        for (var i = 0; i < 3; i++)
        {
            var k = track.Offset(frame) + Vertices[i] * 4;
            px += Barycentric[i] * BinaryPrimitives.ReadInt16LittleEndian(track.Vertices.AsSpan(k)) / 16384;
            py += Barycentric[i] * BinaryPrimitives.ReadInt16LittleEndian(track.Vertices.AsSpan(k + 2)) / 16384;
        }
        return new PointD(px, py);
    }
}
