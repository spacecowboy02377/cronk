using System.Text.Json;
using Cronk.Core.Sessions;

namespace Cronk.Core.Tests.Sessions;

/// <summary>The small rules of bridge/companion.py: stamp(), label() and the folder paths.</summary>
public class SessionTextTests
{
    static JsonElement J(string json) => Records.J(json);

    [Fact] public void StampsTakeSecondsMillisecondsAndIsoTimes()
    {
        Assert.Equal(1733312345.5, SessionText.Stamp(J("1733312345.5")));
        Assert.Equal(1733312345.5, SessionText.Stamp(J("1733312345500")));   // above 1e11: milliseconds
        Assert.Equal(1733312345.123, SessionText.Stamp(J("\"2024-12-04T11:39:05.123Z\"")), 3);
        Assert.Equal(1733312345, SessionText.Stamp(J("\"2024-12-04T12:39:05+01:00\"")));
        Assert.Equal(1, SessionText.Stamp(J("true")));                          // a bool is an int in Python
        Assert.Equal(0, SessionText.Stamp(J("\"yesterday\"")));
        Assert.Equal(0, SessionText.Stamp(J("null")));
        Assert.Equal(0, SessionText.Stamp(J("[1]")));
        Assert.Equal(0, SessionText.Stamp(null));
    }

    [Theory]
    [InlineData("/code/Rocket", "Rocket")]
    [InlineData("/code/Rocket/", "Rocket")]
    [InlineData(@"C:\Users\me\pond", "pond")]
    [InlineData(@"C:\Users\me\pond\.", "pond")]
    [InlineData("C:", "")]
    [InlineData("", "")]
    [InlineData("pond\u0007\u200bside", "pondside")]   // control and format characters aren't printable
    [InlineData("a b", "a b")]                         // the ASCII space is
    public void LabelsAreThePrintableFolderName(string path, string expected) =>
        Assert.Equal(expected, SessionText.Label(path));

    [Fact] public void LabelsStopAt48Characters()
    {
        var name = new string('x', 47) + "😀yz";
        Assert.Equal(new string('x', 47) + "😀", SessionText.Label("/deep/" + name));
    }

    [Theory]
    [InlineData("/first/pond", true)]
    [InlineData(@"C:\first\pond", true)]
    [InlineData("C:/first/pond", true)]
    [InlineData(@"\\server\share\pond", true)]
    [InlineData("C:pond", false)]
    [InlineData("pond", false)]
    [InlineData("", false)]
    public void AbsoluteFoldersFollowPythonOnWindows(string path, bool expected) =>
        Assert.Equal(expected, SessionText.IsAbsolute(path));

    [Theory]
    [InlineData("/first/pond", @"\first\pond")]
    [InlineData(@"C:\first\.\pond\", @"C:\first\pond")]
    [InlineData(@"C:\first\deep\..\pond", @"C:\first\pond")]
    [InlineData(@"C:\..\pond", @"C:\pond")]
    [InlineData(@"C:/first//pond", @"C:\first\pond")]
    [InlineData(@"\\server\share\x\..\pond", @"\\server\share\pond")]
    [InlineData("first/../..", "..")]
    [InlineData("", ".")]
    public void FoldersNormaliseLikeNtpath(string path, string expected) =>
        Assert.Equal(expected, SessionText.NormPath(path));

    [Fact] public void FolderIdsHashTheNormalisedFolder() =>
        Assert.Equal(Records.Sha256(@"C:\first\pond"), SessionText.FolderId(@"C:\first\deep\..\pond\"));

    [Fact] public void AWaitingIdentityNamesAnUnidentifiedRequest()
    {
        var wait = new Waiting("Claude", "s", "pond", "approval");
        Assert.Equal(new WaitingIdentity("Claude", "s", "approval", "unidentified"), wait.Identity);
        Assert.Equal(new WaitingIdentity("Claude", "s", "approval", "A"), (wait with { Request = "A" }).Identity);
    }

    [Fact] public void UpdatesCompareByValue()
    {
        Update Make() => new(5, [new Waiting("Codex", "s", "pond", "question", "Q", 1)], [new Activity("work", "Codex", "pond", "start")], true);
        Assert.Equal(Make(), Make());
        Assert.NotEqual(Make(), Make() with { Busy = false });
        Assert.NotEqual(Make(), Make() with { Events = [] });
    }
}
