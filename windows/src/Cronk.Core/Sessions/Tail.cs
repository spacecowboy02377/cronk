using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cronk.Core.Sessions;

/// <summary>
/// Reads complete JSONL records in bounded chunks, across writes and rotation (bridge/companion.py, <c>Tail</c>).
/// At most 2 MiB per read; a partial last line waits for the rest; truncation or replacement starts over; a file that
/// existed before the reader started is read from 2 MiB before its end. The file is opened only for each read, sharing
/// write and delete so the coding app can keep appending, renaming or replacing it.
/// </summary>
/// <remarks>
/// macOS spotted a replaced file by its inode. Here it is spotted by a new creation time or by a different start of the
/// file (its first 4 KiB, which name the session): Windows can give a file created where another was just renamed away
/// the old one's creation time.
/// </remarks>
public sealed partial class Tail
{
    public const int Limit = 2 * 1024 * 1024;
    private const int HeadLength = 4096;

    private long offset;
    private bool skip;
    private byte[] remainder = [];
    private byte[] head;
    private DateTime created, written;

    /// <param name="initial">True for a file that existed before the reader started.</param>
    public Tail(string path, string source, bool initial)
    {
        (Path, Source) = (path, source);
        var info = Stat(path);
        (created, written) = (info.CreationTimeUtc, info.LastWriteTimeUtc);
        using var stream = Open(path);
        offset = initial ? Math.Max(0, stream.Length - Limit) : 0;
        skip = offset > 0;
        head = ReadHead(stream);
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        Session = stem;
        if (source != "Codex") return;
        var match = Uuid().Match(stem);
        Session = match.Success ? match.Value : stem;
        (Project, Background) = ReadMeta(stream);
    }

    public string Path { get; }
    public string Source { get; }

    /// <summary>The session a record without its own id belongs to: the file name, or a Codex rollout's UUID.</summary>
    public string Session { get; }

    /// <summary>A Codex rollout's project label, from its first line.</summary>
    public string Project { get; } = "";

    /// <summary>A Codex worker (subagent) session: it never greets or alerts.</summary>
    public bool Background { get; }

    /// <summary>The complete records written since the last read. Throws <see cref="IOException"/> when the file is gone.</summary>
    public IReadOnlyList<JsonElement> Read()
    {
        var info = Stat(Path);
        if (info.Length == offset && info.LastWriteTimeUtc == written && info.CreationTimeUtc == created) return [];
        byte[] data;
        using (var stream = Open(Path))
        {
            var size = stream.Length;
            var start = ReadHead(stream);
            if (info.CreationTimeUtc != created || !SameStart(head, start) || size < offset)
                (offset, remainder, skip) = (0, [], false);
            (head, created, written) = (start, info.CreationTimeUtc, info.LastWriteTimeUtc);
            if (offset == size) return [];
            stream.Position = offset;
            var chunk = new byte[Math.Min(Limit, size - offset)];
            var count = stream.ReadAtLeast(chunk, chunk.Length, throwOnEndOfStream: false);
            offset = stream.Position;
            data = [.. remainder, .. chunk.AsSpan(0, count)];
        }
        return Split(data);
    }

    private List<JsonElement> Split(byte[] data)
    {
        var records = new List<JsonElement>();
        var span = data.AsSpan();
        int start = 0, end;
        while ((end = span[start..].IndexOf((byte)'\n')) >= 0)
        {
            var line = data.AsMemory(start, end);
            start += end + 1;
            if (skip)
            {
                skip = false;
                continue;
            }
            if (line.Length == 0 || line.Length > Limit) continue;
            if (Py.Parse(line) is { ValueKind: JsonValueKind.Object } record) records.Add(record);
        }
        remainder = data[start..];
        if (remainder.Length >= Limit) (remainder, skip) = ([], true);
        return records;
    }

    /// <summary>A Codex rollout's first line: its project and whether it is a worker.</summary>
    private static (string Project, bool Background) ReadMeta(FileStream stream)
    {
        stream.Position = 0;
        var buffer = new byte[Math.Min(Limit, stream.Length)];
        var count = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        var line = buffer.AsMemory(0, count);
        var newline = line.Span.IndexOf((byte)'\n');
        if (newline >= 0) line = line[..(newline + 1)];
        if (Py.Parse(line) is not { ValueKind: JsonValueKind.Object } meta || Py.AsString(Py.Get(meta, "type")) != "session_meta")
            return ("", false);
        var payload = Py.Get(meta, "payload");
        if (payload is not null && !Py.IsObject(payload)) return ("", false);
        var origin = Py.Get(payload, "source");
        return (SessionText.Label(Py.Get(payload, "cwd")), Py.IsObject(origin) && Py.Has(origin!.Value, "subagent"));
    }

    private static byte[] ReadHead(FileStream stream)
    {
        stream.Position = 0;
        var head = new byte[Math.Min(HeadLength, stream.Length)];
        var count = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        return count == head.Length ? head : head[..count];
    }

    private static bool SameStart(byte[] before, byte[] now)
    {
        var length = Math.Min(before.Length, now.Length);
        return before.AsSpan(0, length).SequenceEqual(now.AsSpan(0, length));
    }

    private static FileInfo Stat(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? info : throw new FileNotFoundException("The session log is gone.", path);
    }

    private static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1);

    [GeneratedRegex("[0-9a-fA-F-]{36}$")]
    private static partial Regex Uuid();
}
