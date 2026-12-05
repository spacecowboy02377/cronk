using Cronk.Core.Desk;
using Cronk.Core.Life;

namespace Cronk.Core.Tests.Desk;

public class SettingsStoreTests
{
    private static string Fresh() => Path.Combine(TestTemp.Folder("cronk-settings-"), "settings.json");

    [Fact]
    public void ChangesAreSavedAndReadBack()
    {
        var path = Fresh();
        var store = new SettingsStore(path);
        Assert.Equal(new Settings(), store.Current);
        store.Update(s => s with { SizePercent = 150, Perch = new PointD(12, 34) });
        var reopened = new SettingsStore(path);
        Assert.Equal(150, reopened.Current.SizePercent);
        Assert.Equal(new PointD(12, 34), reopened.Current.Perch);
    }

    [Fact]
    public void ItRemembersHisRoutineDeck()
    {
        var path = Fresh();
        IRepertoireMemory memory = new SettingsStore(path);
        Assert.Null(memory.Load());
        memory.Save(new RepertoireMemory(["A", "B", "C"], ["C"], ["A", "B"]));
        var loaded = ((IRepertoireMemory)new SettingsStore(path)).Load();
        Assert.NotNull(loaded);
        Assert.Equal(["A", "B", "C"], loaded!.Catalog);
        Assert.Equal(["C"], loaded.Remaining);
        Assert.Equal(["A", "B"], loaded.Recent);
    }

    [Fact]
    public void AnUnwritableFileKeepsTheChangeForThisRunAndSaysWhy()
    {
        var folder = TestTemp.Folder("cronk-settings-");
        var store = new SettingsStore(folder);                      // a folder where the file should be
        store.Update(s => s with { SizePercent = 70 });
        Assert.Equal(70, store.Current.SizePercent);
        Assert.NotNull(store.LastError);
    }

    [Fact]
    public void OlderFilesWithoutTheNewFieldsStillLoad()
    {
        var path = Fresh();
        File.WriteAllText(path, """{"SizePercent":150,"Perch":{"X":3,"Y":4}}""");
        var settings = new SettingsStore(path).Current;
        Assert.Equal(new Settings(150, new PointD(3, 4)), settings);
        Assert.Null(settings.Repertoire);
    }

    [Fact]
    public void TheOldBerryTossStreakIsIgnoredAndNotWrittenAgain()
    {
        var path = Fresh();
        File.WriteAllText(path, """{"SizePercent":70,"Perch":{"X":3,"Y":4},"BestStreak":12}""");
        var store = new SettingsStore(path);
        Assert.Equal(new Settings(70, new PointD(3, 4)), store.Current);
        store.Update(s => s with { SizePercent = 100 });
        Assert.DoesNotContain("BestStreak", File.ReadAllText(path), StringComparison.Ordinal);
    }
}
