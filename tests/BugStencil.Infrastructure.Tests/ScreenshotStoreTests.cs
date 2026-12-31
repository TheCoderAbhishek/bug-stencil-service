using System.IO.Compression;
using System.Net;
using System.Text;
using BugStencil.Application.Abstractions;
using BugStencil.Infrastructure.Storage;
using Google.Apis.Http;
using Google.Cloud.Storage.V1;

namespace BugStencil.Infrastructure.Tests;

public sealed class LocalScreenshotStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bugstencil-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_image_can_be_saved_read_and_deleted()
    {
        var store = new LocalScreenshotStore(_root);
        await store.SaveAsync("screenshots/a.png", [1, 2, 3], "image/png", Token);

        Assert.Equal([1, 2, 3], await store.ReadAsync("screenshots/a.png", Token));
        await store.DeleteAsync("screenshots/a.png", Token);
        await store.DeleteAsync("screenshots/a.png", Token);
        Assert.Null(await store.ReadAsync("screenshots/a.png", Token));
    }

    [Fact]
    public async Task An_existing_image_is_never_overwritten()
    {
        var store = new LocalScreenshotStore(_root);
        await store.SaveAsync("a.png", [1], "image/png", Token);
        await Assert.ThrowsAsync<StorageUnavailableException>(() => store.SaveAsync("a.png", [2], "image/png", Token));
        Assert.Equal([1], await store.ReadAsync("a.png", Token));
    }

    [Fact]
    public Task A_key_cannot_leave_the_folder() => Assert.ThrowsAsync<ArgumentException>(
        () => new LocalScreenshotStore(_root).ReadAsync("../secret.txt", Token));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}

/// <summary>Runs the real Google client against a stand-in for the storage service. No network is used.</summary>
public sealed class CloudScreenshotStoreTests
{
    private readonly FakeStorageService _service = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_image_can_be_saved_read_and_deleted()
    {
        var store = CreateStore();
        await store.SaveAsync("screenshots/a.png", [1, 2, 3], "image/png", Token);

        Assert.Equal([1, 2, 3], await store.ReadAsync("screenshots/a.png", Token));
        await store.DeleteAsync("screenshots/a.png", Token);
        Assert.Empty(_service.Objects);
    }

    [Fact]
    public async Task An_upload_never_overwrites_and_never_asks_for_public_access()
    {
        await CreateStore().SaveAsync("a.png", [1], "image/png", Token);

        var start = Assert.Single(_service.Requests, r => r.StartsWith("POST", StringComparison.Ordinal));
        Assert.Contains("ifGenerationMatch=0", start);
        Assert.DoesNotContain("predefinedAcl", start);
    }

    [Fact]
    public async Task A_missing_image_reads_as_null_and_deletes_quietly()
    {
        Assert.Null(await CreateStore().ReadAsync("missing.png", Token));
        await CreateStore().DeleteAsync("missing.png", Token);
    }

    [Fact]
    public async Task Service_failures_become_one_exception_type()
    {
        _service.FailWith = HttpStatusCode.Forbidden;
        var store = CreateStore();
        await Assert.ThrowsAsync<StorageUnavailableException>(() => store.SaveAsync("a.png", [1], "image/png", Token));
        await Assert.ThrowsAsync<StorageUnavailableException>(() => store.ReadAsync("a.png", Token));
        await Assert.ThrowsAsync<StorageUnavailableException>(() => store.DeleteAsync("a.png", Token));
    }

    [Fact]
    public async Task Missing_credentials_become_the_same_exception_type()
    {
        var store = new CloudScreenshotStore(
            new Lazy<StorageClient>(() => throw new InvalidOperationException("No credentials.")), "bucket");
        await Assert.ThrowsAsync<StorageUnavailableException>(() => store.ReadAsync("a.png", Token));
    }

    private CloudScreenshotStore CreateStore() => new(
        new Lazy<StorageClient>(() => new StorageClientBuilder
        {
            UnauthenticatedAccess = true,
            HttpClientFactory = new FakeClientFactory(_service),
        }.Build()),
        "bucket");

    private sealed class FakeClientFactory(FakeStorageService service) : HttpClientFactory
    {
        protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => new Forwarder(service);
    }

    private sealed class Forwarder(FakeStorageService service) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            if (request.Content?.Headers.ContentEncoding.Contains("gzip") == true)
            {
                using var plain = new MemoryStream();
                await using var gzip = new GZipStream(new MemoryStream(body), CompressionMode.Decompress);
                await gzip.CopyToAsync(plain, cancellationToken);
                body = plain.ToArray();
            }

            var response = service.Handle(request, body);
            response.RequestMessage = request;
            return response;
        }
    }

    private sealed class FakeStorageService
    {
        public Dictionary<string, byte[]> Objects { get; } = [];

        public List<string> Requests { get; } = [];

        public HttpStatusCode? FailWith { get; set; }

        public HttpResponseMessage Handle(HttpRequestMessage request, byte[] body)
        {
            var uri = request.RequestUri!;
            Requests.Add($"{request.Method} {uri}");
            if (FailWith is { } status)
            {
                return Json(status, $$$"""{"error":{"code":{{{(int)status}}},"message":"refused"}}""");
            }

            if (request.Method == HttpMethod.Post)
            {
                var name = System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("name").GetString()!;
                var started = Json(HttpStatusCode.OK, "{}");
                started.Headers.Location = new Uri($"https://storage.googleapis.com/session?name={Uri.EscapeDataString(name)}");
                return started;
            }

            if (request.Method == HttpMethod.Put)
            {
                var name = Uri.UnescapeDataString(uri.Query["?name=".Length..]);
                Objects[name] = body;
                return Json(HttpStatusCode.OK, $$"""{"name":"{{name}}","bucket":"bucket"}""");
            }

            var key = Uri.UnescapeDataString(uri.AbsolutePath[(uri.AbsolutePath.LastIndexOf("/o/", StringComparison.Ordinal) + 3)..]);
            if (!Objects.TryGetValue(key, out var content))
            {
                return Json(HttpStatusCode.NotFound, """{"error":{"code":404,"message":"missing"}}""");
            }

            if (request.Method == HttpMethod.Delete)
            {
                Objects.Remove(key);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
