namespace Cronk.Core.Sessions;

/// <summary>Where the reader looks and how often. Every part can be replaced, so checks use temp folders and their own time.</summary>
public sealed record SessionReaderOptions
{
    /// <summary>The Claude and Codex folders; null for the environment's (<see cref="SessionRoots.FromEnvironment()"/>).</summary>
    public SessionRoots? Roots { get; init; }

    /// <summary>The ledger file; null for <c>%APPDATA%\Cronk\meals.json</c>.</summary>
    public string? LedgerPath { get; init; }

    /// <summary>Seconds since 1970; null for the wall clock.</summary>
    public Func<double>? Clock { get; init; }

    /// <summary>The relay pipe to serve; null serves none.</summary>
    public string? PipeName { get; init; } = RelayPipe.DefaultName;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(0.8);

    public double RescanSeconds { get; init; } = 5;

    /// <summary>Whether a pid still runs; null for <see cref="ProcessLiveness.IsAlive"/>.</summary>
    public Func<int, bool>? IsAlive { get; init; }
}

/// <summary>
/// The session reader, in-process on a background thread: what the Mac app ran as <c>bridge/companion.py</c>. It sends
/// an <see cref="Update"/> whenever the sessions change, on the caller's choice of thread. Like the Mac's
/// <c>terminationHandler</c>, a reader that dies is restarted once; if it dies again it stays down and
/// <see cref="IsOffline"/> turns true ("Session reader is offline").
/// </summary>
public sealed class SessionReader(SessionReaderOptions? options = null) : IDisposable
{
    private readonly SessionReaderOptions options = options ?? new SessionReaderOptions();
    private readonly ManualResetEvent stopSignal = new(false);
    private SynchronizationContext? deliverOn;
    private RelayServer? relay;
    private Thread? thread;
    private volatile bool stopping, offline;

    /// <summary>
    /// A new report. Raised through the context given to <see cref="Start"/>, or on the reader's thread when there was
    /// none; a handler on the reader's thread must not throw, or the reader counts it as dying.
    /// </summary>
    public event Action<Update>? Updated;

    /// <summary>The reader died twice and stays down. Raised like <see cref="Updated"/>.</summary>
    public event Action? WentOffline;

    public bool IsOffline => offline;

    /// <summary>Why the reader last died, for diagnostics.</summary>
    public Exception? LastError { get; private set; }

    /// <summary>Starts reading. Updates are posted to <paramref name="deliverOn"/> (the UI thread's context), if given.</summary>
    public void Start(SynchronizationContext? deliverOn = null)
    {
        if (thread is not null) throw new InvalidOperationException("The session reader has already started.");
        this.deliverOn = deliverOn;
        if (options.PipeName is { } name)
        {
            relay = new RelayServer(name);
            try
            {
                relay.Start();
            }
            catch
            {
                relay.Dispose();
                relay = null;
                throw;
            }
        }
        thread = new Thread(Supervise) { IsBackground = true, Name = "Cronk session reader" };
        thread.Start();
    }

    /// <summary>Stops reading and saves the ledger. Safe to call more than once.</summary>
    public void Stop()
    {
        stopping = true;
        stopSignal.Set();
        if (thread is not null && thread != Thread.CurrentThread) thread.Join(TimeSpan.FromSeconds(5));
        relay?.Dispose();
    }

    public void Dispose()
    {
        Stop();
        stopSignal.Dispose();
    }

    /// <summary>Runs the reader; restarts it once if it dies, then gives up.</summary>
    private void Supervise()
    {
        for (var deaths = 0; !stopping;)
        {
            try
            {
                Run();
                return;
            }
            catch (Exception e)
            {
                // Anything escaping a turn ends this reader, as an exception ended the Python process.
                if (stopping) return;
                LastError = e;
                if (++deaths < 2) continue;
                offline = true;
                relay?.Dispose();
                Deliver(RaiseOffline);
                return;
            }
        }
    }

    /// <summary>One life of the reader: a fresh start time, model and watcher over the same ledger file.</summary>
    private void Run()
    {
        var clock = options.Clock ?? UnixClock.Now;
        using var ledger = new Ledger(options.LedgerPath ?? Ledger.DefaultPath);
        var loop = new SessionLoop(options.Roots ?? SessionRoots.FromEnvironment(), ledger, clock(),
            options.IsAlive, options.RescanSeconds);
        while (!stopping)
        {
            var relayed = relay?.Drain(SessionLoop.MaxSignals) ?? [];
            if (loop.Step(clock(), relayed) is { } update) Deliver(() => Updated?.Invoke(update));
            stopSignal.WaitOne(options.PollInterval);
        }
    }

    /// <summary>
    /// Tells the app the reader is down. Nothing is left to restart, so a handler that throws is only noted in
    /// <see cref="LastError"/>; on the reader's own thread it would otherwise end the process.
    /// </summary>
    private void RaiseOffline()
    {
        try
        {
            WentOffline?.Invoke();
        }
        catch (Exception e)
        {
            LastError = e;
        }
    }

    private void Deliver(Action raise)
    {
        if (deliverOn is { } context) context.Post(_ => raise(), null);
        else raise();
    }
}
