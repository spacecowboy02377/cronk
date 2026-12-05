using System.IO.Pipes;

namespace Cronk.Core.Sessions;

/// <summary>
/// <c>Cronk.exe --relay Claude|Codex</c>: the project hook (bridge/relay.py). It reads the hook's JSON from stdin, sends
/// the routing fields to the running Cronk, and always returns control to the coding app: every error is swallowed, the
/// exit code is 0, and it is done within 2 s.
/// </summary>
public static class RelayClient
{
    /// <summary>The whole relay, stdin included, gives up after this (the hooks' timeout is 2 s).</summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(1.5);

    /// <summary>How long to wait for a free pipe instance when Cronk is busy with other hooks.</summary>
    public const int ConnectTimeoutMs = 1000;

    /// <summary>Runs the relay. Returns the process exit code: always 0.</summary>
    /// <param name="source"><c>Claude</c> or <c>Codex</c>, from the command line.</param>
    /// <param name="pipeName">The pipe's name; checks use their own.</param>
    public static int Run(string source, TextReader stdin, string pipeName = RelayPipe.DefaultName)
    {
        try
        {
            // Its own thread, not the pool's: the deadline holds however busy the process is.
            var worker = new Thread(() => Forward(source, stdin, pipeName)) { IsBackground = true, Name = "Cronk relay" };
            worker.Start();
            worker.Join(Deadline);
        }
        catch (Exception)
        {
            // A hook must never fail or slow the coding app: whatever went wrong, Cronk just misses this event.
        }
        return 0;
    }

    private static void Forward(string source, TextReader stdin, string pipeName)
    {
        try
        {
            if (RelayMessage.Build(source, stdin.ReadToEnd(), UnixClock.Now()) is not { } message || !Listening(pipeName)) return;
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(ConnectTimeoutMs);
            pipe.Write(message);
            pipe.Flush();
            // A relay that closes before the server has accepted its connection loses its message ("the pipe is being
            // closed"): this happens when hooks queue for a busy pipe. Closing only once the server has read it avoids that.
            if (OperatingSystem.IsWindows()) pipe.WaitForPipeDrain();
        }
        catch (Exception)
        {
            // As above: the hook's work is never Cronk's to fail. (On this thread an escaping exception would end the process.)
        }
    }

    /// <summary>
    /// Whether Cronk serves the pipe. Waiting to connect to a pipe that doesn't exist spins for the whole timeout, so with
    /// Cronk closed every hook would pay it; listing the pipes answers at once and, unlike opening one, doesn't connect.
    /// </summary>
    private static bool Listening(string pipeName)
    {
        if (!OperatingSystem.IsWindows()) return true;
        try
        {
            var path = @"\\.\pipe\" + pipeName;
            return Directory.EnumerateFiles(@"\\.\pipe\").Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;                      // can't tell: try to connect
        }
    }
}
