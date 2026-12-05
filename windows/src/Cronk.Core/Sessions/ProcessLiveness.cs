using System.ComponentModel;
using System.Diagnostics;

namespace Cronk.Core.Sessions;

/// <summary>Whether a process still runs (bridge/companion.py, <c>process_alive</c>). Access denied counts as alive.</summary>
public static class ProcessLiveness
{
    public static bool IsAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;                     // no such process
        }
        catch (InvalidOperationException)
        {
            return false;                     // it exited while we looked
        }
        catch (Win32Exception)
        {
            return true;                      // running, just not ours to open
        }
    }
}
