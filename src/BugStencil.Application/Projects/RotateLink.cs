using BugStencil.Application.Abstractions;
using BugStencil.Domain.Projects;
using MediatR;

namespace BugStencil.Application.Projects;

/// <summary>Creates the first link or replaces the current one. The raw token exists only in this result.</summary>
public sealed record RotateLink(Guid ProjectId) : IRequest<LinkToken>;

public sealed class RotateLinkHandler(IAppDbContext db, ICurrentUser user) : IRequestHandler<RotateLink, LinkToken>
{
    public async Task<LinkToken> Handle(RotateLink request, CancellationToken cancellationToken)
    {
        var project = await db.Projects.GetOwnedAsync(request.ProjectId, user, cancellationToken);
        var token = LinkToken.Generate();
        project.UseLink(token);
        await db.SaveChangesAsync(cancellationToken);
        return token;
    }
}
