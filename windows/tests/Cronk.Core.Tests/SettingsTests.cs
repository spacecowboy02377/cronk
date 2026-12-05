using Cronk.Core.Desk;

namespace Cronk.Core.Tests;

public class SettingsTests
{
    [Fact] public void TheIdleLoops() => Assert.Equal(1, LoopClock.FrameAt(2.0 + 1.0 / 60, 60, 120));

    [Fact] public void SettingsRoundTripAndHealBadSizes()
    {
        var path = Path.Combine(TestTemp.Folder(), "settings.json");
        new Settings(150, new PointD(800, 600)).Save(path);
        Assert.Equal(new Settings(150, new PointD(800, 600)), Settings.Load(path));
        File.WriteAllText(path, """{"SizePercent":42}""");
        Assert.Equal(100, Settings.Load(path).SizePercent);
        Assert.Equal(new Settings(), Settings.Load(path + ".missing"));
    }

    [Fact] public void ThePerchIsSavedAsJustItsCorner()
    {
        var path = Path.Combine(TestTemp.Folder(), "settings.json");
        new Settings(100, new PointD(3, 4)).Save(path);
        Assert.DoesNotContain("Length", File.ReadAllText(path));
    }

    [Fact] public void ACorruptFileGivesTheDefaults()
    {
        var path = Path.Combine(TestTemp.Folder(), "settings.json");
        File.WriteAllText(path, "{ nope");
        Assert.Equal(new Settings(), Settings.Load(path));
    }

    [Fact] public void SavingMakesTheFolder()
    {
        var path = Path.Combine(TestTemp.Folder(), "Cronk", "settings.json");
        new Settings(70).Save(path);
        Assert.Equal(70, Settings.Load(path).SizePercent);
    }
}
