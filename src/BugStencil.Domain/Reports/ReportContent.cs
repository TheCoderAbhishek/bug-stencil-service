using BugStencil.Domain.Scoring;

namespace BugStencil.Domain.Reports;

/// <summary>Everything the reporter wrote, already trimmed. It cannot change after submission.</summary>
public sealed record ReportContent(
    string Title,
    string Description,
    string? PageUrl,
    IReadOnlyList<string> Steps,
    string? Expected,
    string Actual,
    Severity Severity,
    Frequency Frequency,
    DeviceEnvironment Environment)
{
    public ScoreInput ToScoreInput(bool hasScreenshot) =>
        new(Title, Description, Steps, Expected, Actual, hasScreenshot, Environment, Frequency);
}
