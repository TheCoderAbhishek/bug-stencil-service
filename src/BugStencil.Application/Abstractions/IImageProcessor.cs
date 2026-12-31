namespace BugStencil.Application.Abstractions;

public sealed record ProcessedImage(byte[] Content, string ContentType, string Extension);

public interface IImageProcessor
{
    /// <summary>
    /// Checks an uploaded file and re-encodes it without metadata.
    /// Throws <see cref="Errors.ScreenshotRejectedException"/> when the file cannot be accepted.
    /// </summary>
    Task<ProcessedImage> ProcessAsync(byte[] upload, CancellationToken cancellationToken);
}
