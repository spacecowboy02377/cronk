using System.Text;
using Cronk.Core.Art;
using Cronk.Core.Desk;
using Cronk.Core.Sessions;
using Cronk.Core.Sign;

namespace Cronk.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Cronk.exe --relay Claude|Codex: a project's approval hook (bridge/relay.py). Never the desk pet.
        if (args is ["--relay", var source, ..])
            return RelayClient.Run(source, new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)));
        if (args is ["--disconnect", var folder, ..]) return Disconnect(folder);
        if (args is ["--disconnect-hermes", ..]) return DisconnectHermes();

        using var reopen = new EventWaitHandle(false, EventResetMode.AutoReset, ReopenEvent);
        using var single = new Mutex(initiallyOwned: true, @"Local\Cronk", out var first);
        if (!first)
        {
            reopen.Set();   // he is already running: call him back if he went home
            return 0;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        var artFolder = ArtFolder.Find();
        try
        {
            using var art = new ArtLibrary(artFolder, ClipManifest.Load(artFolder));
            using var window = new PetWindow(art, new SettingsStore(Settings.DefaultPath));
            Application.ThreadException += (_, e) => window.Fail(e.Exception);   // say why once and close, never a dialog per frame
            var waiting = ThreadPool.RegisterWaitForSingleObject(reopen, (_, _) => Post(window, window.Reopen), null, Timeout.Infinite, executeOnlyOnce: false);
            try { Application.Run(window); }
            finally { waiting.Unregister(null); }
            return Environment.ExitCode;
        }
        catch (Exception e) when (e is ArtMissingException or InvalidDataException or IOException or KeyNotFoundException or SignFontError)
        {
            MessageBox.Show(e.Message, "Cronk", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    /// <summary>Set by a second Cronk.exe, the way reopening the Mac app calls him back.</summary>
    private const string ReopenEvent = @"Local\Cronk.Reopen";

    /// <summary>Runs <paramref name="action"/> on the window's thread, unless the window is gone or not up yet.</summary>
    private static void Post(Control window, Action action)
    {
        if (!window.IsHandleCreated || window.IsDisposed) return;
        try { window.BeginInvoke(action); }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException) { }   // closing as we were reopened
    }

    /// <summary><c>Cronk.exe --disconnect &lt;project&gt;</c>: takes Cronk's approval hooks out of a project again.</summary>
    private static int Disconnect(string folder)
    {
        try
        {
            new HookConnector(Environment.ProcessPath ?? "Cronk.exe").Disconnect(folder);
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            MessageBox.Show(e.Message, "Cronk couldn’t disconnect the project", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    /// <summary><c>Cronk.exe --disconnect-hermes</c>: takes Cronk's hooks and approvals out of every Hermes Agent profile.</summary>
    private static int DisconnectHermes()
    {
        try
        {
            return new HermesConnector(Environment.ProcessPath ?? "Cronk.exe").Disconnect().Skipped.Count == 0 ? 0 : 1;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(e.Message, "Cronk couldn’t disconnect Hermes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}

/// <summary>His art: the <c>art</c> folder beside Cronk.exe, or windows/artifacts/art while developing.</summary>
internal static class ArtFolder
{
    public static string Find()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "art");
        if (File.Exists(Path.Combine(beside, ClipManifest.FileName))) return beside;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var dev = Path.Combine(dir.FullName, "windows", "artifacts", "art");
            if (File.Exists(Path.Combine(dev, ClipManifest.FileName))) return dev;
        }
        return beside;   // missing: the startup message names where he looked
    }

    /// <summary>His handwriting's base font: <c>fonts</c> beside the art folder (Sources/Art.swift:94).</summary>
    public static string HandwritingFont(string artFolder) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(artFolder))!, "fonts", "relief-singleline", "ReliefSingleLineSVG-Regular.svg");
}
