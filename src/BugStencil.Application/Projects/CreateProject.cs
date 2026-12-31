using BugStencil.Application.Abstractions;
using BugStencil.Application.Behaviors;
using BugStencil.Domain.Projects;
using FluentValidation;
using MediatR;

namespace BugStencil.Application.Projects;

public sealed record CreateProject(string? Name) : IRequest<ProjectDto>;

public sealed class CreateProjectValidator : AbstractValidator<CreateProject>
{
    public CreateProjectValidator() => RuleFor(x => x.Name).RequiredText("Name", 1, Project.NameMaxLength);
}

public sealed class CreateProjectHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock)
    : IRequestHandler<CreateProject, ProjectDto>
{
    public async Task<ProjectDto> Handle(CreateProject request, CancellationToken cancellationToken)
    {
        var project = Project.Create(user.Id, request.Name!, clock.UtcNowMilliseconds());
        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);
        return ProjectDto.From(project);
    }
}
