using BugStencil.Domain.Reports;

namespace BugStencil.Domain.Tests;

public class StatusTransitionTests
{
    private static readonly HashSet<(ReportStatus, ReportStatus)> Allowed =
    [
        (ReportStatus.Open, ReportStatus.InProgress),
        (ReportStatus.InProgress, ReportStatus.Resolved),
        (ReportStatus.Resolved, ReportStatus.Closed),
        (ReportStatus.Resolved, ReportStatus.Open),
        (ReportStatus.Closed, ReportStatus.Open),
    ];

    [Fact]
    public void Only_the_agreed_moves_are_allowed()
    {
        foreach (var from in Enum.GetValues<ReportStatus>())
        {
            foreach (var to in Enum.GetValues<ReportStatus>())
            {
                Assert.True(Allowed.Contains((from, to)) == StatusTransitions.IsAllowed(from, to), $"{from} to {to}");
            }
        }
    }

    [Fact]
    public void A_refused_move_changes_nothing()
    {
        var created = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var content = new ReportContent(
            "Title", "Description", null, ["Step"], null, "Actual", Severity.Low, Frequency.Unknown, DeviceEnvironment.None);
        var report = BugReport.Submit(Guid.NewGuid(), Guid.NewGuid(), content, null, created);

        Assert.False(report.TryMoveTo(ReportStatus.Closed, created.AddHours(1)));
        Assert.Equal(ReportStatus.Open, report.Status);
        Assert.Equal(created, report.UpdatedUtc);

        Assert.True(report.TryMoveTo(ReportStatus.InProgress, created.AddHours(1)));
        Assert.Equal(created.AddHours(1), report.UpdatedUtc);
    }
}
