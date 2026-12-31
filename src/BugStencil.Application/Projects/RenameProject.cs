using BugStencil.Application.Abstractions;
using BugStencil.Application.Behaviors;
using BugStencil.Domain.Projects;
using FluentValidation;
using MediatR;

namespace BugStencil.Application.Projects;

public sealed record RenameProject(Guid ProjectId, string? Name) : IRequest<ProjectDto>;

public sealed class RenameProjectValidator : AbstractValidator<RenameProject>
{
    public RenameProjectValidator() => RuleFor(x => x.Name).RequiredText("Name", 1, Project.NameMaxLength);
}

public sealed class RenameProjectHandler(IAppDbContext db, ICurrentUser user)
    : IRequestHandler<RenameProject, ProjectDto>
{
    public async Task<ProjectDto> Handle(RenameProject request, CancellationToken cancellationToken)
    {
        var project = await db.Projects.GetOwnedAsync(request.ProjectId, user, cancellationToken);
        project.Rename(request.Name!);
        await db.SaveChangesAsync(cancellationToken);
        return ProjectDto.From(project);
    }
}
