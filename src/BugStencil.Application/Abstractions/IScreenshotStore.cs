namespace BugStencil.Application.Abstractions;

/// <summary>Private storage for screenshots. Failures surface as <see cref="StorageUnavailableException"/>.</summary>
public interface IScreenshotStore
{
    Task SaveAsync(string objectKey, byte[] content, string contentType, CancellationToken cancellationToken);

    /// <summary>Returns the image bytes, or null when the object does not exist.</summary>
    Task<byte[]?> ReadAsync(string objectKey, CancellationToken cancellationToken);

    /// <summary>Removes the object. Removing a missing object succeeds.</summary>
    Task DeleteAsync(string objectKey, CancellationToken cancellationToken);
}

public sealed class StorageUnavailableException(string message, Exception inner) : Exception(message, inner);
