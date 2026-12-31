using BugStencil.Api.Contracts;
using BugStencil.Api.Documentation;
using BugStencil.Application.Reports;
using BugStencil.Domain.Reports;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BugStencil.Api.Controllers;

[ApiController]
[Route("api/reports")]
[Tags("Reports")]
[Authorize]
[RequestSizeLimit(RequestLimits.JsonBytes)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class ReportsController(ISender sender) : ControllerBase
{
    /// <summary>List reports</summary>
    /// <remarks>
    /// Covers your own projects only, newest first. Counts follow the project and severity filters but ignore the
    /// status filter, so every status tab can show its number.
    /// </remarks>
    /// <param name="projectId">Only this project.</param>
    /// <param name="status">Only this status.</param>
    /// <param name="severity">Only this severity.</param>
    /// <param name="page">Page number, from 1.</param>
    /// <param name="pageSize">Reports per page, up to 50.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    [HttpGet(Name = "ListReports")]
    [ProducesResponseType<ReportPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ReportPageDto> List(
        [FromQuery] Guid? projectId,
        [FromQuery, AllowedNames(typeof(ReportStatus))] string? status,
        [FromQuery, AllowedNames(typeof(Severity))] string? severity,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = ListReports.DefaultPageSize,
        CancellationToken cancellationToken = default) =>
        await sender.Send(new ListReports(projectId, status, severity, page, pageSize), cancellationToken);

    /// <summary>Get one report</summary>
    [HttpGet("{id:long:min(1)}", Name = "GetReport")]
    [ProducesResponseType<ReportDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ReportDetailDto> Get(long id, CancellationToken cancellationToken) =>
        await sender.Send(new GetReport(id), cancellationToken);

    /// <summary>Change the status</summary>
    /// <remarks>
    /// Allowed moves: Open to InProgress, InProgress to Resolved, Resolved to Closed, and Resolved or Closed back to
    /// Open. A 409 response carries currentStatus and currentVersion.
    /// </remarks>
    [HttpPatch("{id:long:min(1)}/status", Name = "ChangeStatus")]
    [ProducesResponseType<ReportDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ReportDetailDto> ChangeStatus(
        long id, ChangeStatusRequest request, CancellationToken cancellationToken) =>
        await sender.Send(new ChangeStatus(id, request.Status, request.Version), cancellationToken);

    /// <summary>Get the screenshot</summary>
    [HttpGet("{id:long:min(1)}/image", Name = "GetScreenshot")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, "image/png", "image/jpeg")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetImage(long id, CancellationToken cancellationToken)
    {
        var image = await sender.Send(new GetScreenshot(id), cancellationToken);
        return File(image.Content, image.ContentType);
    }
}
