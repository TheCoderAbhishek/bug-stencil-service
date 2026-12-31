using System.Text.Json;
using BugStencil.Api.Contracts;
using BugStencil.Api.Errors;
using BugStencil.Api.Security;
using BugStencil.Application.Errors;
using BugStencil.Application.Intake;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace BugStencil.Api.Controllers;

[ApiController]
[Route("api/intake/{token}")]
[Tags("Client form")]
[AllowAnonymous]
public sealed class IntakeController(ISender sender, IOptions<JsonOptions> json) : ControllerBase
{
    /// <summary>Open a reporting link</summary>
    /// <remarks>Returns only the project name.</remarks>
    [HttpGet(Name = "GetIntake")]
    [ProducesResponseType<IntakeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IntakeDto> Get(string token, CancellationToken cancellationToken) =>
        await sender.Send(new GetIntake(token), cancellationToken);

    /// <summary>Send a report</summary>
    /// <remarks>
    /// The server calculates the score. Repeating a request with the same submission ID returns the first receipt
    /// with status 200 and creates nothing new. Each link accepts ten requests per minute.
    /// </remarks>
    [HttpPost(Name = "SubmitReport")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(RequestLimits.IntakeBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = RequestLimits.IntakeBytes, ValueLengthLimit = RequestLimits.ReportJsonBytes)]
    [ReadFormFirst]
    [EnableRateLimiting(IntakeRateLimit.Policy)]
    [ProducesResponseType<ReceiptDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ReceiptDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ReceiptDto>> Submit(
        string token, [FromForm] IntakeForm form, CancellationToken cancellationToken)
    {
        var command = new SubmitReport(
            token, ReadReport(form.Report), await ReadFileAsync(form.Screenshot, cancellationToken));
        var result = await sender.Send(command, cancellationToken);
        return result.IsNew ? StatusCode(StatusCodes.Status201Created, result.Receipt) : result.Receipt;
    }

    private ReportSubmission ReadReport(string? text)
    {
        const string field = "report";
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new RequestInvalidException([new FieldError(field, FieldCodes.Required, "The report part is required.")]);
        }

        try
        {
            return JsonSerializer.Deserialize<ReportSubmission>(text, json.Value.JsonSerializerOptions)
                ?? throw new RequestInvalidException(
                    [new FieldError(field, FieldCodes.Required, "The report part is required.")]);
        }
        catch (JsonException exception)
        {
            throw ModelStateErrors.From(exception, field);
        }
    }

    private static async Task<byte[]?> ReadFileAsync(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return null;
        }

        if (file.Length > RequestLimits.ScreenshotBytes)
        {
            throw ScreenshotRejectedException.TooLarge();
        }

        var content = new byte[file.Length];
        await using var stream = file.OpenReadStream();
        await stream.ReadExactlyAsync(content, cancellationToken);
        return content;
    }
}
