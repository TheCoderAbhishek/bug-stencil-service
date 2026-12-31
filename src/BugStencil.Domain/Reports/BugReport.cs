using System.Globalization;
using BugStencil.Domain.Scoring;

namespace BugStencil.Domain.Reports;

/// <summary>One submitted report. Only its status can change.</summary>
public sealed class BugReport
{
    private BugReport()
    {
    }

    public long Id { get; private set; }

    public Guid ProjectId { get; private set; }

    /// <summary>Chosen by the client, so a retry of the same submission is recognised.</summary>
    public Guid SubmissionId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public string? PageUrl { get; private set; }

    public string[] Steps { get; private set; } = [];

    public string? Expected { get; private set; }

    public string Actual { get; private set; } = string.Empty;

    public Severity Severity { get; private set; }

    public Frequency Frequency { get; private set; }

    public ReportStatus Status { get; private set; }

    public byte Score { get; private set; }

    public string? Browser { get; private set; }

    public string? Platform { get; private set; }

    public int? Width { get; private set; }

    public int? Height { get; private set; }

    public bool Confirmed { get; private set; }

    public DateTime CreatedUtc { get; private set; }

    public DateTime UpdatedUtc { get; private set; }

    public byte[] Version { get; private set; } = [];

    public Screenshot? Screenshot { get; private set; }

    public string Reference => ToReference(Id);

    public static string ToReference(long id) => string.Create(CultureInfo.InvariantCulture, $"RK-{id}");

    /// <summary>Creates an open report and calculates its score. A score sent by a client is never used.</summary>
    public static BugReport Submit(
        Guid projectId, Guid submissionId, ReportContent content, Screenshot? screenshot, DateTime nowUtc) => new()
        {
            ProjectId = projectId,
            SubmissionId = submissionId,
            Title = content.Title,
            Description = content.Description,
            PageUrl = content.PageUrl,
            Steps = [.. content.Steps],
            Expected = content.Expected,
            Actual = content.Actual,
            Severity = content.Severity,
            Frequency = content.Frequency,
            Status = ReportStatus.Open,
            Browser = content.Environment.Browser,
            Platform = content.Environment.Platform,
            Width = content.Environment.Width,
            Height = content.Environment.Height,
            Confirmed = content.Environment.Confirmed,
            Screenshot = screenshot,
            Score = (byte)ScoreCalculator.Calculate(content.ToScoreInput(screenshot is not null)).Points,
            CreatedUtc = nowUtc,
            UpdatedUtc = nowUtc,
        };

    /// <summary>Moves the report to a new status. Returns false, and changes nothing, when the move is not allowed.</summary>
    public bool TryMoveTo(ReportStatus target, DateTime nowUtc)
    {
        if (!StatusTransitions.IsAllowed(Status, target))
        {
            return false;
        }

        Status = target;
        UpdatedUtc = nowUtc;
        return true;
    }
}
