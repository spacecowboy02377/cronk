using System.Text.Json.Nodes;
using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>tools/connect.py as HookConnector, plus Disconnect and IsConnected.</summary>
public class HookConnectorTests
{
    const string Exe = @"C:\Program Files\Cronk\Cronk.exe";
    readonly string project = Path.Combine(Temp(), "project");
    readonly string record = Path.Combine(Temp(), "Cronk", "connections.json");

    public HookConnectorTests() => Directory.CreateDirectory(project);

    HookConnector Connector(string exe = Exe) => new(exe, record);

    string Claude => Path.Combine(project, ".claude", "settings.local.json");
    string Codex => Path.Combine(project, ".codex", "hooks.json");

    static JsonNode Read(string path) => JsonNode.Parse(File.ReadAllText(path))!;

    static void Write(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    static void AssertSameJson(string expected, string path) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), Read(path)), File.ReadAllText(path));

    [Fact] public void ProjectHookRoundTrip()
    {
        const string original = """{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"existing"}]}]}, "other":true}""";
        Write(Claude, original);
        Connector().Connect(project);
        var once = File.ReadAllBytes(Claude);
        Connector().Connect(project);
        Assert.Equal(once, File.ReadAllBytes(Claude));
        Connector().Disconnect(project);
        AssertSameJson(original, Claude);
    }

    [Fact] public void ConnectWritesTheSameHookGroupsAsTheMac()
    {
        Assert.Equal([Codex, Claude], Connector().Connect(project));
        static string Group(string source) =>
            $$"""[{"hooks":[{"type":"command","command":"\"C:\\Program Files\\Cronk\\Cronk.exe\" --relay {{source}}","timeout":2}]}]""";
        var codex = Read(Codex)["hooks"]!.AsObject();
        Assert.Equal(["PermissionRequest", "PostToolUse", "Stop"], codex.Select(e => e.Key));
        Assert.All(codex, e => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Group("Codex")), e.Value)));
        var claude = Read(Claude)["hooks"]!.AsObject();
        Assert.Equal(["PermissionRequest", "PostToolUse", "Stop", "PostToolUseFailure", "SessionStart", "UserPromptSubmit"], claude.Select(e => e.Key));
        Assert.All(claude, e => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Group("Claude")), e.Value)));
        Assert.Equal("\"C:\\Program Files\\Cronk\\Cronk.exe\" --relay Claude", Connector().CommandFor("Claude"));
        Assert.EndsWith("}\n", File.ReadAllText(Claude));
    }

    [Fact] public void ReconnectingChangesNothing()
    {
        Connector().Connect(project);
        var (claude, codex) = (File.ReadAllBytes(Claude), File.ReadAllBytes(Codex));
        var written = File.GetLastWriteTimeUtc(Claude);
        Assert.Empty(Connector().Connect(project));
        Assert.Equal(claude, File.ReadAllBytes(Claude));
        Assert.Equal(codex, File.ReadAllBytes(Codex));
        Assert.Equal(written, File.GetLastWriteTimeUtc(Claude));
    }

    [Fact] public void DisconnectLeavesForeignHooksAndRemovesWhatCronkCreated()
    {
        const string original = """
            {"permissions":{"allow":["Bash(ls)"]},
             "hooks":{"PermissionRequest":[{"matcher":"Bash","hooks":[{"type":"command","command":"notify.exe"}]}],"Notification":[]}}
            """;
        Write(Claude, original);
        Connector().Connect(project);
        Assert.Equal([Codex, Claude], Connector().Disconnect(project));
        AssertSameJson(original, Claude);                                  // even the empty Notification list stays
        Assert.False(Directory.Exists(Path.Combine(project, ".codex")));   // Cronk made it, nothing else is in it
    }

    [Fact] public void AFileCronkCreatedKeepsWhatOthersAddedToIt()
    {
        Connector().Connect(project);
        var settings = Read(Claude).AsObject();
        settings["permissions"] = JsonNode.Parse("""{"allow":["Bash(ls)"]}""");   // Claude Code remembers an approval
        File.WriteAllText(Claude, settings.ToJsonString());
        Connector().Disconnect(project);
        AssertSameJson("""{"permissions":{"allow":["Bash(ls)"]}}""", Claude);
    }

    [Fact] public void AFileThatWasAlreadyThereStaysEvenWhenEmpty()
    {
        Write(Claude, "{}");
        Directory.CreateDirectory(Path.Combine(project, ".codex"));
        File.WriteAllText(Path.Combine(project, ".codex", "config.toml"), "");
        Connector().Connect(project);
        Connector().Disconnect(project);
        AssertSameJson("{}", Claude);
        Assert.False(File.Exists(Codex));                                   // Cronk made the file...
        Assert.True(Directory.Exists(Path.Combine(project, ".codex")));     // ...but not the folder
    }

    [Fact] public void AMovedCronkReplacesItsOldHooks()
    {
        Connector(@"D:\Old\Cronk.exe").Connect(project);
        Assert.Equal([Codex, Claude], Connector().Connect(project));
        var commands = Read(Claude)["hooks"]!.AsObject().SelectMany(e => e.Value!.AsArray())
            .Select(g => (string)g!["hooks"]![0]!["command"]!).Distinct();
        Assert.Equal([Connector().CommandFor("Claude")], commands);
        Assert.Equal([Codex, Claude], Connector(@"E:\Elsewhere\Cronk.exe").Disconnect(project));   // any Cronk's hooks go
        Assert.False(Directory.Exists(Path.Combine(project, ".claude")));
    }

    [Fact] public void IsConnectedSaysWhetherAnyCronkHookIsThere()
    {
        Assert.False(Connector().IsConnected(project));
        Connector().Connect(project);
        Assert.True(Connector().IsConnected(project));
        Assert.True(Connector(@"D:\Other\Cronk.exe").IsConnected(project));
        File.Delete(Claude);
        Assert.True(Connector().IsConnected(project));                      // Codex alone still counts
        Connector().Disconnect(project);
        Assert.False(Connector().IsConnected(project));
    }

    [Fact] public void AMissingProjectIsRefused() =>
        Assert.Throws<DirectoryNotFoundException>(() => Connector().Connect(Path.Combine(project, "nope")));

    [Fact] public void ABrokenSettingsFileIsNeverOverwritten()
    {
        Write(Claude, "{ nope");
        Assert.Throws<InvalidDataException>(() => Connector().Connect(project));
        Assert.Equal("{ nope", File.ReadAllText(Claude));
        Assert.False(File.Exists(Codex));                                   // nothing is half connected
        Assert.Empty(Connector().Disconnect(project));
        Assert.Equal("{ nope", File.ReadAllText(Claude));
    }

    [Fact] public void ASettingsFileWithRepeatedKeysIsRefusedNotThrownAt()
    {
        Write(Claude, """{"hooks":{},"hooks":{}}""");
        Assert.Throws<InvalidDataException>(() => Connector().Connect(project));
        Assert.False(Connector().IsConnected(project));
        Assert.Empty(Connector().Disconnect(project));
    }

    [Fact] public void ASettingsFileWithTextThatCantBeWrittenBackIsRefused()
    {
        const string settings = """{"note":"cut \ud83d","hooks":{}}""";
        Write(Claude, settings);
        Assert.Throws<InvalidDataException>(() => Connector().Connect(project));
        Assert.Equal(settings, File.ReadAllText(Claude));
        Assert.False(Connector().IsConnected(project));
        Assert.Empty(Connector().Disconnect(project));
    }

    [Fact] public void AFailedWriteStillRemembersWhatCronkCreatedBeforeIt()
    {
        Directory.CreateDirectory(Claude);                                  // a folder where the settings file goes
        var failure = Record.Exception(() => Connector().Connect(project));
        Assert.True(failure is IOException or UnauthorizedAccessException, $"threw {failure}");
        Assert.True(File.Exists(Codex));                                    // Codex was written first
        Directory.Delete(Claude);
        Connector().Disconnect(project);
        Assert.False(Directory.Exists(Path.Combine(project, ".codex")));    // and is cleaned up as Cronk's own
    }

    [Fact] public void HooksThatAreNotAnObjectAreRefused()
    {
        Write(Claude, """{"hooks":[]}""");
        Assert.Throws<InvalidDataException>(() => Connector().Connect(project));
        Assert.Equal("""{"hooks":[]}""", File.ReadAllText(Claude));
    }
}
