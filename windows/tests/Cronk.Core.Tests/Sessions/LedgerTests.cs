using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>The ledger: receipts with seen amounts, and hashed chat and folder encounters, in a JSON file.</summary>
public class LedgerTests
{
    [Fact] public void ReceiptsCreditOnlyWhatIsNewAndLive()
    {
        using var ledger = Ledger.InMemory();
        Assert.Equal(0, ledger.Eat("r", 40, live: false));
        Assert.Equal(20, ledger.Eat("r", 60));
        Assert.Equal(0, ledger.Eat("r", 50));
        Assert.Equal(0, ledger.Eat("", 10));
        Assert.Equal(0, ledger.Eat("x", 0));
        Assert.Equal(0, ledger.Eat("x", null));   // not a Python int
        Assert.Equal(20, ledger.Total);
    }

    [Fact] public void EncountersAreHashedAndRemembered()
    {
        var path = Path.Combine(Temp(), "Cronk", "meals.json");
        using (var ledger = new Ledger(path))
        {
            Assert.True(ledger.First("chat", "Claude/s"));
            Assert.False(ledger.First("chat", "Claude/s"));
            Assert.True(ledger.First("folder", "", new string('a', 64)));
        }
        var text = File.ReadAllText(path);
        Assert.DoesNotContain("Claude/s", text);
        Assert.Contains("chat/" + Sha256("Claude/s"), text);
        using var reopened = new Ledger(path);
        Assert.False(reopened.First("chat", "Claude/s"));
        Assert.False(reopened.First("folder", "", new string('a', 64)));
        Assert.True(reopened.First("chat", "Codex/s"));
    }

    [Fact] public void ACorruptLedgerIsSetAsideAndStartsAfresh()
    {
        var path = Path.Combine(Temp(), "meals.json");
        File.WriteAllText(path, "{ nope");
        using (var ledger = new Ledger(path))
        {
            Assert.Equal(0, ledger.Total);
            ledger.Eat("r", 5);
        }
        Assert.Equal("{ nope", File.ReadAllText(path + ".corrupt"));
        using var reopened = new Ledger(path);
        Assert.Equal(5, reopened.Total);
    }

    [Fact] public void AnOlderLedgerWithoutSeenAmountsCountsThemAsSeen()
    {
        var path = Path.Combine(Temp(), "meals.json");
        File.WriteAllText(path, """{"meals":{"r":{"amount":30}},"encounters":[]}""");
        using var ledger = new Ledger(path);
        Assert.Equal(30, ledger.Total);
        Assert.Equal(0, ledger.Eat("r", 30));
        Assert.Equal(5, ledger.Eat("r", 35));
    }
}
