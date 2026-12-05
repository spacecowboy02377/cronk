using System.Collections.Concurrent;
using System.IO.Pipes;

namespace Cronk.Core.Sessions;

/// <summary>
/// The reader's end of <c>\\.\pipe\cronk-events</c>: it takes one message per connection from the relays and queues it
/// for the next poll, as the Mac's reader drained its datagram socket. Only the current user can connect. A message over
/// <see cref="RelayPipe.MaxMessage"/> bytes is dropped, as a cut datagram was. From <see cref="Start"/> until
/// <see cref="Dispose"/> the pipe always exists: each listener opens its next instance before reading a connection.
/// </summary>
public sealed class RelayServer(string pipeName = RelayPipe.DefaultName) : IDisposable
{
    /// <summary>Connections taken at once; a relay that finds them all busy waits briefly for one.</summary>
    private const int Listeners = 4;

    /// <summary>Messages kept for the next poll at most; beyond that (a stalled reader) new ones are dropped.</summary>
    private const int Backlog = 1024;

    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Pauses between failures in a row: 50 ms, doubling up to 1 s.</summary>
    private const int FirstPauseMs = 50, LongestPauseMs = 1000;

    private readonly ConcurrentQueue<byte[]> queue = new();
    private readonly CancellationTokenSource stop = new();
    private Task[] listeners = [];
    private int disposed;

    /// <summary>The last failure to serve the pipe, for diagnostics. Serving goes on after it.</summary>
    public Exception? LastError { get; private set; }

    /// <summary>Opens the pipe (it exists when this returns) and starts listening. Throws when the pipe can't be made.</summary>
    public void Start()
    {
        if (listeners.Length > 0) throw new InvalidOperationException("The relay server is already running.");
        var token = stop.Token;
        var opened = new List<NamedPipeServerStream>(Listeners);
        try
        {
            for (var i = 0; i < Listeners; i++) opened.Add(Open());
        }
        catch
        {
            foreach (var instance in opened) instance.Dispose();
            throw;
        }
        listeners = [.. opened.Select(instance => Task.Run(() => Listen(instance, token)))];
    }

    /// <summary>Takes up to <paramref name="max"/> queued messages, oldest first.</summary>
    public IReadOnlyList<byte[]> Drain(int max)
    {
        var taken = new List<byte[]>();
        while (taken.Count < max && queue.TryDequeue(out var message)) taken.Add(message);
        return taken;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Cancel();
        bool ended;
        try
        {
            ended = Task.WaitAll(listeners, StopTimeout);
        }
        catch (AggregateException)
        {
            // The listeners end by cancellation; anything else was already kept in LastError.
            ended = true;
        }
        if (ended) stop.Dispose();            // a listener still winding down keeps reading its token
    }

    private NamedPipeServerStream Open() =>
        new(pipeName, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, RelayPipe.MaxMessage + 1, 0);

    private async Task Listen(NamedPipeServerStream? instance, CancellationToken token)
    {
        var failures = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    instance ??= Open();
                    await instance.WaitForConnectionAsync(token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    // A relay that left before it was accepted (retried at once), or the name held by someone else or
                    // a pipe that keeps failing (retried after a growing pause, so a lasting fault doesn't spin).
                    LastError = e;
                    instance?.Dispose();
                    instance = null;
                    failures++;
                    if (e is not IOException || failures > 1) await Pause(failures, token);
                    continue;
                }
                failures = 0;
                var connected = instance;
                instance = TryOpen();
                await using (connected)
                    if (await ReadMessage(connected, token) is { } message && queue.Count < Backlog) queue.Enqueue(message);
            }
        }
        finally
        {
            instance?.Dispose();
        }
    }

    /// <summary>The next instance, opened before the current connection is read; null if that fails (retried in the loop).</summary>
    private NamedPipeServerStream? TryOpen()
    {
        try
        {
            return Open();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LastError = e;
            return null;
        }
    }

    /// <summary>The bytes up to the relay closing its end; null when too long, too slow, or cut off.</summary>
    private async Task<byte[]?> ReadMessage(NamedPipeServerStream server, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(ReadTimeout);
        var buffer = new byte[RelayPipe.MaxMessage + 1];
        var length = 0;
        try
        {
            int read;
            while ((read = await server.ReadAsync(buffer.AsMemory(length), timeout.Token)) > 0)
            {
                length += read;
                if (length > RelayPipe.MaxMessage) return null;
            }
            return buffer[..length];
        }
        catch (OperationCanceledException)
        {
            return null;                      // a relay that never finished, or stopping
        }
        catch (IOException e)
        {
            LastError = e;                    // a relay that went away mid-message
            return null;
        }
    }

    private static async Task Pause(int failures, CancellationToken token)
    {
        var pause = Math.Min(LongestPauseMs, FirstPauseMs << Math.Min(failures - 1, 5));
        try
        {
            await Task.Delay(pause, token);
        }
        catch (OperationCanceledException)
        {
            // Stopping: the loop ends on its own check.
        }
    }
}
