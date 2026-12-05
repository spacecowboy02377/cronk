using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cronk.Core.Sessions;

/// <summary>
/// Connects a project's approval alerts (tools/connect.py): Cronk's relay hook in <c>.codex\hooks.json</c> and
/// <c>.claude\settings.local.json</c>, other hooks and settings left as they are. Disconnect removes Cronk's hooks again,
/// and deletes a hook file or its folder only when Cronk created it and nothing else is left in it. What Cronk created
/// is remembered in <c>%APPDATA%\Cronk\connections.json</c>.
/// </summary>
public sealed class HookConnector
{
    private readonly string exe;
    private readonly string recordPath;

    /// <param name="relayExecutable">The Cronk.exe the hooks run, as <c>"&lt;path&gt;" --relay Claude</c>.</param>
    /// <param name="recordPath">Where to remember the files and folders Cronk created; null for the default.</param>
    public HookConnector(string relayExecutable, string? recordPath = null)
    {
        if (string.IsNullOrWhiteSpace(relayExecutable) || relayExecutable.Contains('"'))
            throw new ArgumentException("Give the path of Cronk.exe.", nameof(relayExecutable));
        exe = Path.GetFullPath(relayExecutable);
        this.recordPath = recordPath ?? DefaultRecordPath;
    }

    public static string DefaultRecordPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cronk", "connections.json");

    /// <summary>The hook command for <paramref name="source"/> (<c>Claude</c> or <c>Codex</c>).</summary>
    public string CommandFor(string source) => $"\"{exe}\" --relay {source}";

    /// <summary>Adds Cronk's hooks to <paramref name="projectFolder"/>. Returns the files it changed (none when already connected).</summary>
    /// <exception cref="DirectoryNotFoundException">The folder doesn't exist.</exception>
    /// <exception cref="InvalidDataException">A hook file isn't JSON Cronk can safely change; nothing was written.</exception>
    /// <exception cref="IOException">A hook file couldn't be written (an <see cref="UnauthorizedAccessException"/> too).</exception>
    public IReadOnlyList<string> Connect(string projectFolder)
    {
        var files = Files(projectFolder);
        var plans = files.Select(f => (File: f, Config: f.Connected(CommandFor(f.Source)))).ToArray();
        var changed = new List<string>();
        var created = Record.Load(recordPath);
        try
        {
            foreach (var (file, config) in plans)
            {
                if (config is null) continue;
                var (newFolder, newFile) = (!Directory.Exists(file.Folder), !File.Exists(file.Path));
                file.Write(config);
                if (newFolder) created.Add(file.Folder);
                if (newFile) created.Add(file.Path);
                changed.Add(file.Path);
            }
        }
        finally
        {
            // Saved even when a later file fails, so what was already made is still known as Cronk's.
            if (changed.Count > 0) created.Save(recordPath);
        }
        return changed;
    }

    /// <summary>Removes Cronk's hooks (from any Cronk.exe) from <paramref name="projectFolder"/>. Returns the files it changed or deleted.</summary>
    /// <exception cref="DirectoryNotFoundException">The folder doesn't exist.</exception>
    public IReadOnlyList<string> Disconnect(string projectFolder)
    {
        var changed = new List<string>();
        var created = Record.Load(recordPath);
        foreach (var file in Files(projectFolder))
        {
            if (file.Disconnected() is not { } config) continue;
            if (config.Count == 0 && created.Contains(file.Path))
            {
                File.Delete(file.Path);
                if (created.Contains(file.Folder) && !Directory.EnumerateFileSystemEntries(file.Folder).Any())
                    Directory.Delete(file.Folder);
            }
            else file.Write(config);
            created.Remove(file.Path);
            created.Remove(file.Folder);
            changed.Add(file.Path);
        }
        if (changed.Count > 0) created.Save(recordPath);
        return changed;
    }

    /// <summary>Whether any of Cronk's hooks are in <paramref name="projectFolder"/>, so the menu can offer to disconnect it.</summary>
    public bool IsConnected(string projectFolder) =>
        Directory.Exists(projectFolder) && Files(projectFolder).Any(f => f.HasCronk());

    /// <summary>The two hook files, Codex first as connect.py did.</summary>
    private static HookFile[] Files(string projectFolder)
    {
        var project = Path.GetFullPath(projectFolder);
        if (!Directory.Exists(project)) throw new DirectoryNotFoundException($"Choose a project directory: {project} doesn't exist.");
        return
        [
            new HookFile(Path.Combine(project, ".codex", "hooks.json"), "Codex"),
            new HookFile(Path.Combine(project, ".claude", "settings.local.json"), "Claude"),
        ];
    }

    /// <summary>The files and folders Cronk created, by full path.</summary>
    private sealed class Record
    {
        private readonly HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);

        public static Record Load(string path)
        {
            var record = new Record();
            try
            {
                if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path), documentOptions: HookFile.Parsing)?["created"] is JsonArray created)
                    foreach (var item in created)
                        if (item?.GetValueKind() == JsonValueKind.String) record.paths.Add(item.GetValue<string>());
            }
            catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
            {
                // A damaged record only means Cronk forgets what it made: it then deletes nothing.
            }
            return record;
        }

        public bool Contains(string path) => paths.Contains(path);
        public void Add(string path) => paths.Add(path);
        public void Remove(string path) => paths.Remove(path);

        public void Save(string path)
        {
            var json = new JsonObject { ["created"] = new JsonArray([.. paths.Order(StringComparer.OrdinalIgnoreCase).Select(p => JsonValue.Create(p))]) };
            AtomicFile.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(json, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
