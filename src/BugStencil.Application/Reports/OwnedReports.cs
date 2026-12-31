using BugStencil.Application.Abstractions;
using BugStencil.Domain.Reports;

namespace BugStencil.Application.Reports;

internal static class OwnedReports
{
    /// <summary>Limits a query to reports in the signed-in developer's projects.</summary>
    public static IQueryable<BugReport> OwnedReportsOf(this IAppDbContext db, ICurrentUser user)
    {
        var ownerId = user.Id;
        return db.Reports.Where(r => db.Projects.Any(p => p.Id == r.ProjectId && p.OwnerId == ownerId));
    }
}
