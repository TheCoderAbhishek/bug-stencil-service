using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using BugStencil.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace BugStencil.Application.Projects;

internal static class OwnedProjects
{
    /// <summary>Loads a project for changing. Someone else's project looks exactly like a missing one.</summary>
    public static async Task<Project> GetOwnedAsync(
        this DbSet<Project> projects, Guid projectId, ICurrentUser user, CancellationToken cancellationToken)
    {
        var ownerId = user.Id;
        return await projects.SingleOrDefaultAsync(p => p.Id == projectId && p.OwnerId == ownerId, cancellationToken)
            ?? throw NotFoundException.Resource();
    }
}
