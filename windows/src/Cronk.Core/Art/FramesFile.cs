using System.Buffers.Binary;
using System.IO.Compression;

namespace Cronk.Core.Art;

/// <summary>
/// Independently decodable frames, the Mac's container (tools/pack.swift:13-43, Sources/Art.swift:143-159):
/// <c>Count + 1</c> little-endian uint32 absolute offsets, then each frame's payload. Frame i is the bytes
/// from offset[i] to offset[i+1]. Payloads are raw DEFLATE here (the Mac uses LZFSE, which .NET can't read),
/// each inflating to side × side × 4 bytes of premultiplied RGBA.
/// </summary>
public sealed class FramesFile
{
    private readonly byte[] _data;
    private readonly uint[] _offsets;
    private readonly int _frameBytes;
    private readonly string _path;

    private FramesFile(string path, byte[] data, uint[] offsets, int side)
    {
        _path = path;
        _data = data;
        _offsets = offsets;
        _frameBytes = side * side * 4;
    }

    public int Count => _offsets.Length - 1;

    public static void Write(Stream output, IReadOnlyList<byte[]> rawFrames)
    {
        var header = (rawFrames.Count + 1) * 4;
        var payloads = new List<byte[]>(rawFrames.Count);
        foreach (var frame in rawFrames)
        {
            using var buffer = new MemoryStream();
            using (var deflate = new DeflateStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
                deflate.Write(frame);
            payloads.Add(buffer.ToArray());
        }
        Span<byte> word = stackalloc byte[4];
        var offset = (uint)header;
        foreach (var payload in payloads.Prepend([]))
        {
            offset += (uint)payload.Length;
            BinaryPrimitives.WriteUInt32LittleEndian(word, offset);
            output.Write(word);
        }
        foreach (var payload in payloads) output.Write(payload);
    }

    public static FramesFile Open(string path, int side)
    {
        if (!File.Exists(path)) throw new ArtMissingException(path);
        var data = File.ReadAllBytes(path);
        void check(bool ok, string why) { if (!ok) throw new InvalidDataException($"{path} is corrupt: {why}"); }
        check(data.Length >= 8, "too short");
        var first = BinaryPrimitives.ReadUInt32LittleEndian(data);
        check(first % 4 == 0 && first >= 8 && first <= data.Length, "bad header");
        var offsets = new uint[first / 4];
        for (var i = 0; i < offsets.Length; i++)
            offsets[i] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i * 4));
        for (var i = 1; i < offsets.Length; i++)
            check(offsets[i] >= offsets[i - 1] && offsets[i] <= data.Length, $"frame {i - 1} runs past the file");
        return new FramesFile(path, data, offsets, side);
    }

    /// <summary>Inflates frame <paramref name="index"/> into a new side × side × 4 premultiplied RGBA buffer.</summary>
    public byte[] Frame(int index)
    {
        var output = new byte[_frameBytes];
        Frame(index, output);
        return output;
    }

    /// <summary>Inflates frame <paramref name="index"/> into <paramref name="output"/> (exactly side × side × 4 bytes).</summary>
    public void Frame(int index, Span<byte> output)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        if (output.Length != _frameBytes) throw new ArgumentException($"Frame buffer must be {_frameBytes} bytes", nameof(output));
        var start = (int)_offsets[index];
        var length = (int)(_offsets[index + 1] - _offsets[index]);
        using var deflate = new DeflateStream(new MemoryStream(_data, start, length, writable: false), CompressionMode.Decompress);
        try
        {
            var read = 0;
            while (read < output.Length)
            {
                var n = deflate.Read(output[read..]);
                if (n == 0) break;
                read += n;
            }
            if (read != output.Length || deflate.ReadByte() != -1)
                throw new InvalidDataException($"{_path} is corrupt: frame {index} isn't {_frameBytes} bytes");
        }
        catch (InvalidDataException) { throw; }
        catch (IOException e) { throw new InvalidDataException($"{_path} is corrupt: frame {index}: {e.Message}", e); }
    }
}
