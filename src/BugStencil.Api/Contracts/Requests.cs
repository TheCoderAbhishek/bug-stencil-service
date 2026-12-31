using System.ComponentModel;
using BugStencil.Api.Documentation;
using BugStencil.Domain.Reports;

namespace BugStencil.Api.Contracts;

public sealed record CredentialsRequest(
    [property: Description("A valid email address, up to 256 characters.")] string? Email,
    [property: Description("12 to 128 characters.")] string? Password);

public sealed record ProjectNameRequest([property: Description("1 to 100 characters.")] string? Name);

public sealed record ChangeStatusRequest(
    [property: AllowedNames(typeof(ReportStatus))] string? Status,
    [property: Description("The version from the last report response.")] string? Version);

/// <summary>The two parts of an intake request.</summary>
public sealed class IntakeForm
{
    [Description("The report as JSON text.")]
    public string? Report { get; set; }

    [Description("One PNG or JPEG image, up to 5 MiB and 12 megapixels.")]
    public IFormFile? Screenshot { get; set; }
}
