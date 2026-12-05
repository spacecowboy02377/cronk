using System.Text;
using Cronk.Core.Sessions;
using static Cronk.Core.Tests.Sessions.Records;

namespace Cronk.Core.Tests.Sessions;

/// <summary>The tail rules: bounded reads, partial lines, truncation and replacement, the start of a big existing file.</summary>
public class TailTests
{
    static string Line(int n) => $$"""{"n":{{n}}}""";

    static int[] Numbers(Tail tail) => [.. tail.Read().Select(o => o.GetProperty("n").GetInt32())];

    static string NewLog(string text)
    {
        var path = Path.Combine(Temp(), "session.jsonl");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact] public void ANewFileIsReadFromTheStartAndKeepsPartialLines()
    {
        var path = NewLog(Line(1) + "\n" + Line(2));
        var tail = new Tail(path, "Claude", initial: false);
        Assert.Equal([1], Numbers(tail));
        Assert.Empty(Numbers(tail));
        File.AppendAllText(path, "\n" + Line(3) + "\n");
        Assert.Equal([2, 3], Numbers(tail));
        Assert.Equal("session", tail.Session);
    }

    [Fact] public void ABigExistingFileStartsTwoMegabytesFromTheEnd()
    {
        var filler = new StringBuilder();
        var n = 0;
        while (filler.Length < Tail.Limit + 10000) filler.Append(Line(n++)).Append('\n');
        var path = NewLog(filler.ToString());
        var numbers = Numbers(new Tail(path, "Claude", initial: true));
        Assert.Equal(n - 1, numbers[^1]);
        Assert.True(numbers[0] > 500);                                          // the start was skipped
        Assert.Equal(Enumerable.Range(numbers[0], numbers.Length), numbers);   // the cut line was skipped, not misread
        var fresh = new Tail(path, "Claude", initial: false);                   // a new file is read whole, 2 MiB a poll
        Assert.Equal(n, fresh.Read().Count + fresh.Read().Count + fresh.Read().Count);
    }

    [Fact] public void TruncationStartsOver()
    {
        var path = NewLog(Line(1) + "\n" + Line(2) + "\n");
        var tail = new Tail(path, "Claude", initial: false);
        Assert.Equal([1, 2], Numbers(tail));
        File.WriteAllText(path, Line(3) + "\n");
        Assert.Equal([3], Numbers(tail));
    }

    [Fact] public void AReplacedFileStartsOverEvenWhenLonger()
    {
        var path = NewLog(Line(1) + "\n");
        var tail = new Tail(path, "Claude", initial: false);
        Assert.Equal([1], Numbers(tail));
        File.Move(path, path + ".old");
        File.WriteAllText(path, Line(7) + "\n" + Line(8) + "\n");
        Assert.Equal([7, 8], Numbers(tail));
    }

    [Fact] public void AnOverlongLineIsSkippedWhole()
    {
        var path = NewLog(Line(1) + "\n" + "{\"x\":\"" + new string('a', Tail.Limit * 2) + "\"}\n" + Line(2) + "\n");
        var tail = new Tail(path, "Claude", initial: false);
        var seen = new List<int>();
        for (var i = 0; i < 4; i++) seen.AddRange(Numbers(tail));
        Assert.Equal([1, 2], seen);
    }

    [Fact] public void BrokenAndNonObjectLinesAreSkipped()
    {
        var path = NewLog("nope\n[1]\n\r\n" + Line(4) + "\r\n");
        Assert.Equal([4], Numbers(new Tail(path, "Claude", initial: false)));
    }

    [Fact] public void ALineThatIsNotUtf8IsSkippedAsPythonDoes()
    {
        var path = Path.Combine(Temp(), "session.jsonl");
        File.WriteAllBytes(path, [.. Encoding.UTF8.GetBytes("""{"n":5,"s":" """), 0xFF, .. Encoding.UTF8.GetBytes("\"}\n" + Line(6) + "\n")]);
        Assert.Equal([6], Numbers(new Tail(path, "Claude", initial: false)));
    }

    [Fact] public void ACutEmojiInTextIsKeptButInAKeyTheLineIsSkipped()
    {
        var path = Path.Combine(Temp(), "session.jsonl");
        File.WriteAllText(path, """{"n":5,"s":"cut \ud83d"}""" + "\n" + """{"\ud83d":1,"n":6}""" + "\n" + Line(7) + "\n");
        Assert.Equal([5, 7], Numbers(new Tail(path, "Claude", initial: false)));
    }

    [Fact] public void ACodexWorkerIsKnownByItsFirstLine()
    {
        var path = Path.Combine(Temp(), "rollout-0199a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b.jsonl");
        File.WriteAllText(path, """{"type":"session_meta","payload":{"cwd":"/work/pond","source":{"subagent":{}}}}""" + "\n");
        var tail = new Tail(path, "Codex", initial: false);
        Assert.Equal(("0199a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b", "pond", true), (tail.Session, tail.Project, tail.Background));
    }
}
