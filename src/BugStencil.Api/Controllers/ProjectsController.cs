using BugStencil.Api.Contracts;
using BugStencil.Application.Projects;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BugStencil.Api.Controllers;

[ApiController]
[Route("api/projects")]
[Tags("Projects")]
[Authorize]
[RequestSizeLimit(RequestLimits.JsonBytes)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class ProjectsController(ISender sender, IOptions<AppOptions> app) : ControllerBase
{
    /// <summary>List your projects</summary>
    /// <remarks>Newest first.</remarks>
    [HttpGet(Name = "ListProjects")]
    [ProducesResponseType<IReadOnlyList<ProjectDto>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<ProjectDto>> List(CancellationToken cancellationToken) =>
        await sender.Send(new ListProjects(), cancellationToken);

    /// <summary>Create a project</summary>
    /// <remarks>A new project has no reporting link yet.</remarks>
    [HttpPost(Name = "CreateProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ProjectDto>> Create(ProjectNameRequest request, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, await sender.Send(new CreateProject(request.Name), cancellationToken));

    /// <summary>Rename a project</summary>
    [HttpPatch("{id:guid}", Name = "RenameProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ProjectDto> Rename(Guid id, ProjectNameRequest request, CancellationToken cancellationToken) =>
        await sender.Send(new RenameProject(id, request.Name), cancellationToken);

    /// <summary>Create or replace the reporting link</summary>
    /// <remarks>
    /// The full link appears only in this response. Any earlier link stops working at once.
    /// </remarks>
    [HttpPost("{id:guid}/link", Name = "RotateLink")]
    [ProducesResponseType<LinkResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<LinkResponse> RotateLink(Guid id, CancellationToken cancellationToken)
    {
        var token = await sender.Send(new RotateLink(id), cancellationToken);
        return new LinkResponse(app.Value.LinkFor(token.Value));
    }

    /// <summary>Disable the reporting link</summary>
    /// <remarks>Existing reports stay available. Repeating the call also returns 204.</remarks>
    [HttpDelete("{id:guid}/link", Name = "DisableLink")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DisableLink(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new DisableLink(id), cancellationToken);
        return NoContent();
    }
}
