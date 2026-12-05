namespace Cronk.Core.Life;

/// <summary>
/// What <see cref="IdleRepertoire"/> remembers across restarts. The Mac keeps it in UserDefaults under
/// <see cref="Key"/> as <c>{"catalog": [...], "remaining": [...], "recent": [...]}</c> (Sources/IdleLife.swift:100).
/// </summary>
/// <param name="Catalog">Every routine dealt when it was saved: anything not in it is new and gets dealt.</param>
/// <param name="Remaining">The takes still owed this round of the shuffle.</param>
/// <param name="Recent">The last takes started, oldest first, at most six.</param>
public sealed record RepertoireMemory(IReadOnlyList<string> Catalog, IReadOnlyList<string> Remaining, IReadOnlyList<string> Recent)
{
    /// <summary>The Mac's UserDefaults key (Sources/IdleLife.swift:18); a natural name for the settings entry.</summary>
    public const string Key = "idleRepertoire";
}

/// <summary>Where the repertoire's memory lives: the Mac's UserDefaults, the Windows settings file.</summary>
public interface IRepertoireMemory
{
    /// <summary>What was saved last, or null if nothing was.</summary>
    RepertoireMemory? Load();

    void Save(RepertoireMemory memory);
}

/// <summary>A memory that lasts as long as the process: for checks, and until the settings file backs it.</summary>
public sealed class InMemoryRepertoireMemory(RepertoireMemory? stored = null) : IRepertoireMemory
{
    private RepertoireMemory? _stored = stored;

    public RepertoireMemory? Load() => _stored;

    public void Save(RepertoireMemory memory) => _stored = memory ?? throw new ArgumentNullException(nameof(memory));

    /// <summary>Forgets everything, as <c>removeObject(forKey:)</c> does.</summary>
    public void Clear() => _stored = null;
}
