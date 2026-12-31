namespace BugStencil.Api;

internal static class RequestLimits
{
    public const int JsonBytes = 64 * 1024;
    public const int IntakeBytes = 6 * 1024 * 1024;
    public const int ScreenshotBytes = 5 * 1024 * 1024;

    /// <summary>Room for the longest valid report, even when every character is written as an escape.</summary>
    public const int ReportJsonBytes = 256 * 1024;
}
