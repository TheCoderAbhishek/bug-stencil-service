using BugStencil.Application.Abstractions;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BugStencil.Application.Projects;

public sealed record ListProjects : IRequest<IReadOnlyList<ProjectDto>>;

public sealed class ListProjectsHandler(IAppDbContext db, ICurrentUser user)
    : IRequestHandler<ListProjects, IReadOnlyList<ProjectDto>>
{
    public async Task<IReadOnlyList<ProjectDto>> Handle(ListProjects request, CancellationToken cancellationToken)
    {
        var ownerId = user.Id;
        return await db.Projects.AsNoTracking()
            .Where(p => p.OwnerId == ownerId)
            .OrderByDescending(p => p.CreatedUtc).ThenByDescending(p => p.Id)
            .Select(p => new ProjectDto(p.Id, p.Name, p.LinkHash != null, p.CreatedUtc))
            .ToListAsync(cancellationToken);
    }
}
