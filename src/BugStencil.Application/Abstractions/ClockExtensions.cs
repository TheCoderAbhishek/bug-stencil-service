namespace BugStencil.Application.Abstractions;

public static class ClockExtensions
{
    /// <summary>The current UTC time in whole milliseconds, which is what the database stores.</summary>
    public static DateTime UtcNowMilliseconds(this TimeProvider clock)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
    }
}
