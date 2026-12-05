namespace Cronk.Core.Sessions;

/// <summary>Seconds since 1970, as Python's <c>time.time()</c>: the reader's time and the records' times.</summary>
public static class UnixClock
{
    public static double Now() => Of(DateTime.UtcNow);

    public static double Of(DateTime utc) => (utc - DateTime.UnixEpoch).TotalSeconds;
}
