using System.Net;
using BugStencil.Application.Abstractions;
using Google;
using Google.Cloud.Storage.V1;

namespace BugStencil.Infrastructure.Storage;

/// <summary>Keeps screenshots in a private Google Cloud Storage bucket, using application default credentials.</summary>
internal sealed class CloudScreenshotStore(Lazy<StorageClient> client, string bucket) : IScreenshotStore
{
    public Task SaveAsync(string objectKey, byte[] content, string contentType, CancellationToken cancellationToken) =>
        RunAsync("save", async () =>
        {
            using var stream = new MemoryStream(content, writable: false);

            // Generation 0 means "only if the object does not exist yet".
            await client.Value.UploadObjectAsync(
                bucket, objectKey, contentType, stream,
                new UploadObjectOptions { IfGenerationMatch = 0 }, cancellationToken);
            return true;
        });

    public Task<byte[]?> ReadAsync(string objectKey, CancellationToken cancellationToken) =>
        RunAsync<byte[]?>("read", async () =>
        {
            using var stream = new MemoryStream();
            try
            {
                await client.Value.DownloadObjectAsync(bucket, objectKey, stream, cancellationToken: cancellationToken);
                return stream.ToArray();
            }
            catch (GoogleApiException exception) when (exception.HttpStatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
        });

    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken) =>
        RunAsync("delete", async () =>
        {
            try
            {
                await client.Value.DeleteObjectAsync(bucket, objectKey, cancellationToken: cancellationToken);
            }
            catch (GoogleApiException exception) when (exception.HttpStatusCode == HttpStatusCode.NotFound)
            {
                // Already gone.
            }

            return true;
        });

    private static async Task<T> RunAsync<T>(string action, Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (Exception exception) when (exception is GoogleApiException or HttpRequestException or IOException
            or InvalidOperationException
            || exception is TaskCanceledException { InnerException: TimeoutException })
        {
            throw new StorageUnavailableException($"Could not {action} a screenshot in cloud storage.", exception);
        }
    }
}
