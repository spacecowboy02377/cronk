using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>Where sessions are found: candidates() and claude_session_owners() of bridge/companion.py.</summary>
public class SessionRootsTests
{
    static void Touch(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
    }

    [Fact] public void CandidatesAreCodexThenClaudeAtTheirDepths()
    {
        var home = Temp();
        var roots = SessionRoots.UnderHome(home);
        Touch(Path.Combine(home, ".codex", "sessions", "2026", "12", "04", "a.jsonl"));
        Touch(Path.Combine(home, ".codex", "sessions", "2026", "12", "b.jsonl"));          // too shallow
        Touch(Path.Combine(home, ".claude", "projects", "p", "c.jsonl"));
        Touch(Path.Combine(home, ".claude", "projects", "p", "d.json"));                   // not a transcript
        Touch(Path.Combine(home, ".claude", "projects", "p", "q", "e.jsonl"));             // too deep
        Assert.Equal([("a.jsonl", "Codex"), ("c.jsonl", "Claude")],
            roots.Candidates().Select(c => (Path.GetFileName(c.Path), c.Source)));
    }

    [Fact] public void MissingRootsHaveNoCandidates() =>
        Assert.Empty(SessionRoots.UnderHome(Path.Combine(Temp(), "nobody")).Candidates());

    [Fact] public void OwnersComeFromTheSessionsFolder()
    {
        var home = Temp();
        var roots = SessionRoots.UnderHome(home);
        Assert.Null(roots.ClaudeSessionOwners());                                          // liveness unknown
        var sessions = Path.Combine(home, ".claude", "sessions");
        Directory.CreateDirectory(sessions);
        File.WriteAllText(Path.Combine(sessions, "1.json"), """{"pid": 1204, "sessionId": "a"}""");
        File.WriteAllText(Path.Combine(sessions, "2.json"), """{"pid": "88", "sessionId": "b"}""");
        File.WriteAllText(Path.Combine(sessions, "3.json"), """{"pid": null, "sessionId": "c"}""");
        File.WriteAllText(Path.Combine(sessions, "4.json"), """{"sessionId": "d"}""");
        File.WriteAllText(Path.Combine(sessions, "5.json"), "nope");
        var owners = roots.ClaudeSessionOwners()!;
        Assert.Equal(new Dictionary<string, int> { ["a"] = 1204, ["b"] = 88 }, owners);
    }

    [Fact] public void TheEnvironmentChoosesTheRoots()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = SessionRoots.FromEnvironment(name => name == "CODEX_HOME" ? @"D:\codex" : null);
        Assert.Equal((Path.Combine(home, ".claude"), @"D:\codex"), (roots.ClaudeHome, roots.CodexHome));
        roots = SessionRoots.FromEnvironment(name => name == "CLAUDE_CONFIG_DIR" ? @"D:\claude" : "");
        Assert.Equal((@"D:\claude", Path.Combine(home, ".codex")), (roots.ClaudeHome, roots.CodexHome));
    }

    [Fact] public void ThisProcessIsAliveAndAnUnknownOneIsNot()
    {
        Assert.True(ProcessLiveness.IsAlive(Environment.ProcessId));
        Assert.False(ProcessLiveness.IsAlive(-5));
    }
}
