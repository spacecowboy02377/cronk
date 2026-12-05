using Cronk.Core.Sign;
using static Cronk.Core.Tests.Sign.SignFixture;

namespace Cronk.Core.Tests.Sign;

/// <summary>tests/sign/main.swift:336-355: message variants and phrase readability.</summary>
public class SignMessagesTests
{
    [Fact] public void PickerNeverRepeats()
    {
        var p = new VariantPicker(seed: 9);
        var last = -1;
        for (var n = 0; n < 50; n++)
        {
            var i = p.Next("approval", count: 3);
            Assert.True(i != last && i is >= 0 and < 3, "no immediate repeat");
            last = i;
        }
    }

    [Fact] public void AuthoredPhrasesReadable()
    {
        foreach (var phrase in SignMessages.Authored)
        {
            var plan = Layout(phrase, "tamagocode", 2);
            Assert.True(new System.Globalization.StringInfo(phrase).LengthInTextElements <= 12, $"{phrase} is at most 12 characters");
            Assert.True(plan.CapHeight(part: 0) * FaceHeight >= 9, $"{phrase} reads at Classic size");
        }
    }

    [Fact] public void MarchSwapsToHellooOutOfSight()
    {
        // He marches with the note's own words until it faces away, then it reads HELLOOO, and it
        // keeps reading HELLOOO afterwards: the words never change in plain view.
        Assert.True(SignMessages.Marching(frame: 0, swap: 200, before: "need ur OK!") == "need ur OK!", "his own words until the swap");
        Assert.True(SignMessages.Marching(frame: 200, swap: 200, before: "need ur OK!") == "HELLOOO", "HELLOOO from the swap");
        Assert.True(SignMessages.Run(after: SignBeat.March, main: "need ur OK!") == "HELLOOO", "the note keeps HELLOOO after the march");
        Assert.True(SignMessages.Run(after: SignBeat.Point, main: "need ur OK!") == "need ur OK!", "other beats keep the run's words");
    }

    // Beyond the Swift checks: what the app asks of SignMessages.

    [Fact] public void TheMainLineCountsOrPicksFromItsPool()
    {
        var pick = new VariantPicker(seed: 1);
        Assert.Equal("3 need u!", SignMessages.Main(new AlertSummary(AlertKind.Question, 3, ["a"], 0), pick));
        Assert.Contains(SignMessages.Main(new AlertSummary(AlertKind.Approval, 1, ["a"], 0), pick), SignMessages.Approval);
        Assert.Contains(SignMessages.Main(new AlertSummary(AlertKind.Question, 1, ["a"], 0), pick), SignMessages.Question);
        Assert.Contains(SignMessages.Finished(pick), SignMessages.Done);
    }

    [Fact] public void TheSmallLineRotatesProjectsEveryThreeSeconds()
    {
        var alert = new AlertSummary(AlertKind.Approval, 2, ["api", "web"], 0) { Sources = ["Claude"] };
        Assert.Equal(["api", "api", "web", "api"], new[] { -5.0, 2.9, 3.0, 6.0 }.Select(t => SignMessages.Project(alert, t)));
        Assert.Equal("Claude", SignMessages.Source(alert, now: 1));
        Assert.Null(SignMessages.Source(alert, now: 4));
        var none = new AlertSummary(AlertKind.Approval, 0, [], 0);
        Assert.Null(SignMessages.Project(none, 1));
        Assert.Null(SignMessages.Source(none, 1));
    }

    [Fact] public void ASingleVariantNeedsNoDice()
    {
        var pick = new VariantPicker(seed: 1);
        Assert.Equal(0, pick.Next("x", count: 1));
        Assert.Equal(0, pick.Next("x", count: 0));
    }

    [Fact] public void StableSeedsSurviveARestart()
    {
        Assert.Equal(SignMessage.SeedFor("need ur OK!"), SignMessage.SeedFor("need ur OK!"));
        Assert.NotEqual(SignMessage.SeedFor("need ur OK!"), SignMessage.SeedFor("ur OK pls!"));
        Assert.All(SignMessages.Authored, phrase => Assert.InRange(SignMessage.SeedFor(phrase), 0UL, 999_999UL));
        // FNV-1a 64 of the UTF-8 bytes, mod 1 000 000: fixed values, the same in every process.
        Assert.Equal(14_695_981_039_346_656_037UL % 1_000_000, SignMessage.SeedFor(""));
        Assert.Equal(SignMessage.SeedFor("caf\u00e9"), SignMessage.SeedFor("cafe\u0301"));
    }
}
