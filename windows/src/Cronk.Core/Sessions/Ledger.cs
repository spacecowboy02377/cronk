using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cronk.Core.Sessions;

/// <summary>
/// One receipt per model response; Claude can repeat a message with higher usage (bridge/companion.py, <c>Ledger</c>).
/// The sqlite tables become one JSON file with the same two tables: receipts with their credited and seen amounts, and
/// hashed chat and folder encounters. Changes are kept in memory and written atomically by <see cref="Flush"/>, which the
/// reader calls once per poll.
/// </summary>
public sealed class Ledger : IDisposable
{
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cronk", "meals.json");

    private readonly string? path;
    private readonly Dictionary<string, (long Amount, long Seen)> meals = [];
    private readonly HashSet<string> known = [];
    private bool dirty;

    /// <summary>Opens the ledger at <paramref name="path"/>. A corrupt file is kept beside it as <c>.corrupt</c> and the ledger starts empty.</summary>
    public Ledger(string? path)
    {
        this.path = path;
        if (path is null || Load(path) is not { } file) return;
        foreach (var (receipt, row) in file.Meals ?? []) meals[receipt] = (row.Amount, row.Seen ?? row.Amount);
        known.UnionWith(file.Encounters ?? []);
        Total = meals.Values.Sum(m => m.Amount);
    }

    /// <summary>A ledger that is never written (Python's <c>":memory:"</c>).</summary>
    public static Ledger InMemory() => new(null);

    /// <summary>Everything credited so far.</summary>
    public long Total { get; private set; }

    /// <summary>True the first time this chat or folder is met. The value is stored only as its SHA-256.</summary>
    public bool First(string kind, string value, string? digest = null)
    {
        var identity = kind + "/" + (string.IsNullOrEmpty(digest) ? Hash(value) : digest);
        if (!known.Add(identity)) return false;
        dirty = true;
        return true;
    }

    /// <summary>
    /// Credits what <paramref name="amount"/> adds over what this receipt was seen with before, when live. A replayed
    /// receipt is only marked as seen. <paramref name="amount"/> is null when the record's value isn't an int.
    /// </summary>
    public long Eat(string receipt, long? amount, bool live = true)
    {
        if (amount is not { } value || value <= 0 || string.IsNullOrEmpty(receipt)) return 0;
        var (credited, seen) = meals.GetValueOrDefault(receipt);
        var delta = live ? Math.Max(0, value - seen) : 0;
        if (value > seen)
        {
            meals[receipt] = (credited + delta, value);
            dirty = true;
        }
        Total += delta;
        return delta;
    }

    /// <summary>Writes the ledger if it changed. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when it can't.</summary>
    public void Flush()
    {
        if (!dirty || path is null) return;
        var file = new LedgerFile
        {
            Meals = meals.ToDictionary(m => m.Key, m => new MealRow { Amount = m.Value.Amount, Seen = m.Value.Seen }),
            Encounters = [.. known],
        };
        AtomicFile.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(file));
        dirty = false;
    }

    /// <summary>Flushes, or keeps the changes for the next try when the file can't be written right now.</summary>
    public bool TryFlush()
    {
        try
        {
            Flush();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes what is left. A failure here loses at most the last poll's receipts, which the next start replays as
    /// already seen (no double credit), so it is not raised from <see cref="Dispose"/>.
    /// </summary>
    public void Dispose() => TryFlush();

    private static LedgerFile? Load(string path)
    {
        if (!File.Exists(path)) return null;
        var bytes = ReadShared(path);
        try
        {
            if (System.Text.Unicode.Utf8.IsValid(bytes)) return JsonSerializer.Deserialize<LedgerFile>(bytes);
        }
        catch (JsonException)
        {
            // Kept below as corrupt.
        }
        File.WriteAllBytes(path + ".corrupt", bytes);
        return null;
    }

    /// <summary>
    /// The file's bytes, waiting up to about 3 s for whoever holds it (an antivirus scan, a backup), as sqlite's
    /// connect timeout did. Throws when it stays locked.
    /// </summary>
    private static byte[] ReadShared(string path)
    {
        const int attempts = 10;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return copy.ToArray();
            }
            catch (IOException) when (attempt < attempts && File.Exists(path))
            {
                Thread.Sleep(LockedRetry);
            }
        }
    }

    private static readonly TimeSpan LockedRetry = TimeSpan.FromMilliseconds(300);

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed class LedgerFile
    {
        [JsonPropertyName("meals")] public Dictionary<string, MealRow>? Meals { get; set; }
        [JsonPropertyName("encounters")] public List<string>? Encounters { get; set; }
    }

    /// <summary>A receipt's row. Older ledgers have no <c>seen</c>: it equals the amount, as the sqlite migration set it.</summary>
    private sealed class MealRow
    {
        [JsonPropertyName("amount")] public long Amount { get; set; }
        [JsonPropertyName("seen")] public long? Seen { get; set; }
    }
}
