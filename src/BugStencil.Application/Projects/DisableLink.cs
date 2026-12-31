using BugStencil.Application.Abstractions;
using MediatR;

namespace BugStencil.Application.Projects;

/// <summary>Stops the reporting link. Repeating the call succeeds. Existing reports stay available.</summary>
public sealed record DisableLink(Guid ProjectId) : IRequest;

public sealed class DisableLinkHandler(IAppDbContext db, ICurrentUser user) : IRequestHandler<DisableLink>
{
    public async Task Handle(DisableLink request, CancellationToken cancellationToken)
    {
        var project = await db.Projects.GetOwnedAsync(request.ProjectId, user, cancellationToken);
        project.DisableLink();
        await db.SaveChangesAsync(cancellationToken);
    }
}
