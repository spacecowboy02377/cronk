using System.Diagnostics;
using Cronk.Core.Life;

namespace Cronk.Core.Desk;

/// <summary>
/// His settings file, kept current: every change is saved at once (the Mac's UserDefaults). It also remembers
/// his routine deck. A file that can't be written keeps the change for this run and records why in
/// <see cref="LastError"/>.
/// </summary>
public sealed class SettingsStore(string path) : IRepertoireMemory
{
    public Settings Current { get; private set; } = Settings.Load(path);

    /// <summary>Why the last save failed, or null after a good one.</summary>
    public Exception? LastError { get; private set; }

    public void Update(Func<Settings, Settings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Current = change(Current);
        try
        {
            Current.Save(path);
            LastError = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            LastError = e;
            Trace.WriteLine($"Cronk: couldn't save settings to {path}: {e.Message}");
        }
    }

    RepertoireMemory? IRepertoireMemory.Load() => Current.Repertoire;

    void IRepertoireMemory.Save(RepertoireMemory memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        Update(s => s with { Repertoire = memory });
    }
}
