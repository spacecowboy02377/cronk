namespace Cronk.Core.Desk;

public static class LoopClock
{
    /// <summary>
    /// The frame of a looping clip <paramref name="elapsedSeconds"/> after it started. The epsilon keeps
    /// exact frame times on their frame (Sources/Companion.swift:601).
    /// </summary>
    public static int FrameAt(double elapsedSeconds, int fps, int frames)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frames);
        var index = (long)Math.Floor(Math.Max(0, elapsedSeconds) * fps + 0.000001);
        return (int)(index % frames);
    }
}
