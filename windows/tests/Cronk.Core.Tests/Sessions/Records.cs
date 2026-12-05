using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Cronk.Core.Tests.Sessions;

/// <summary>Helpers for the session checks: JSON records and temp folders.</summary>
static class Records
{
    public static JsonElement J(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    public static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static string Temp() => TestTemp.Folder("cronk-sessions-");

    /// <summary>A pipe name no other check or running Cronk uses.</summary>
    public static string PipeName() => "cronk-test-" + Guid.NewGuid().ToString("N");

    public static double Now() => (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds;

    /// <summary>A number the way Python's json.dumps writes it, so files carry the same values.</summary>
    public static string Num(double value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
}
