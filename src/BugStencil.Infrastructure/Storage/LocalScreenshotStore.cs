using BugStencil.Application.Abstractions;

namespace BugStencil.Infrastructure.Storage;

/// <summary>Keeps screenshots in a folder. For development and tests only.</summary>
internal sealed class LocalScreenshotStore(string root) : IScreenshotStore
{
    private readonly string _root = Path.GetFullPath(root);

    public Task SaveAsync(string objectKey, byte[] content, string contentType, CancellationToken cancellationToken) =>
        RunAsync("save", async () =>
        {
            var path = Resolve(objectKey);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await file.WriteAsync(content, cancellationToken);
            return true;
        });

    public Task<byte[]?> ReadAsync(string objectKey, CancellationToken cancellationToken) =>
        RunAsync<byte[]?>("read", async () =>
        {
            var path = Resolve(objectKey);
            return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
        });

    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken) =>
        RunAsync("delete", () =>
        {
            var path = Resolve(objectKey);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return Task.FromResult(true);
        });

    private string Resolve(string objectKey)
    {
        var path = Path.GetFullPath(Path.Combine(_root, objectKey));
        return path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw new ArgumentException("The object key leaves the storage folder.", nameof(objectKey));
    }

    private static async Task<T> RunAsync<T>(string action, Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new StorageUnavailableException($"Could not {action} a screenshot in the local folder.", exception);
        }
    }
}
