namespace BugStencil.Domain.Reports;

/// <summary>How bad the reporter says the problem is. It never changes the completeness score.</summary>
public enum Severity
{
    Low,
    Medium,
    High,
    Critical,
}

public enum Frequency
{
    Unknown,
    Once,
    Sometimes,
    Always,
}

public enum ReportStatus
{
    Open,
    InProgress,
    Resolved,
    Closed,
}
