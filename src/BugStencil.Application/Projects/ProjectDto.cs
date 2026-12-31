using BugStencil.Domain.Projects;

namespace BugStencil.Application.Projects;

public sealed record ProjectDto(Guid Id, string Name, bool LinkEnabled, DateTime CreatedUtc)
{
    public static ProjectDto From(Project project) =>
        new(project.Id, project.Name, project.LinkEnabled, project.CreatedUtc);
}
