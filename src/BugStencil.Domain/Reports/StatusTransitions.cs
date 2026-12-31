namespace BugStencil.Domain.Reports;

/// <summary>Open → InProgress → Resolved → Closed, and back to Open for retesting.</summary>
public static class StatusTransitions
{
    public static bool IsAllowed(ReportStatus from, ReportStatus to) => (from, to) switch
    {
        (ReportStatus.Open, ReportStatus.InProgress) => true,
        (ReportStatus.InProgress, ReportStatus.Resolved) => true,
        (ReportStatus.Resolved, ReportStatus.Closed) => true,
        (ReportStatus.Resolved, ReportStatus.Open) => true,
        (ReportStatus.Closed, ReportStatus.Open) => true,
        _ => false,
    };
}
