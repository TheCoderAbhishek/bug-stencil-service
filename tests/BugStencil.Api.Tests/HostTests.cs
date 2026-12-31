using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BugStencil.Api.Tests;

public sealed class HostTests(SqlServer sql) : IDisposable
{
    private readonly TestApp _app = new(sql);

    [Theory]
    [InlineData("/api")]
    [InlineData("/api/unknown")]
    [InlineData("/api/projects/not-a-guid/other")]
    public async Task Unknown_api_addresses_answer_with_json(string url)
    {
        var client = await _app.SignInNewDeveloperAsync();
        await client.GetAsync(url).ExpectProblem(HttpStatusCode.NotFound, "not_found");
        await client.PostAsync(url).ExpectProblem(HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Api_responses_carry_the_security_headers()
    {
        using var response = await _app.CreateApiClient().GetAsync("/api/session");
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Health_answers_without_a_session()
    {
        using var response = await _app.CreateApiClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Scalar_is_the_start_page_in_development()
    {
        var client = _app.CreateApiClient();
        using var root = await client.GetAsync("/");
        Assert.Equal("/scalar", root.Headers.Location?.ToString());
        using var page = await client.GetAsync("/scalar/");
        Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>
    /// The web app is built against this file. After an intended change, run the tests once with
    /// UPDATE_CONTRACTS=1 to rewrite it.
    /// </summary>
    [Fact]
    public async Task The_published_contract_matches_the_api()
    {
        var served = JsonNode.Parse(await _app.CreateApiClient().Http.GetStringAsync(
            "/openapi/v1.json", TestContext.Current.CancellationToken))!;
        Assert.Equal(12, served["paths"]!.AsObject().Count);
        Assert.Equal(15, served["paths"]!.AsObject().Sum(p => p.Value!.AsObject().Count));

        if (Environment.GetEnvironmentVariable("UPDATE_CONTRACTS") == "1")
        {
            var target = Path.Combine(FindRepository(), "contracts", "openapi.json");
            await File.WriteAllTextAsync(
                target,
                served.ToJsonString(new() { WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n",
                TestContext.Current.CancellationToken);
            return;
        }

        var published = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "contracts", "openapi.json"), TestContext.Current.CancellationToken));
        Assert.True(JsonNode.DeepEquals(published, served), "contracts/openapi.json is out of date. See the comment on this test.");
    }

    [Fact]
    public async Task Hosted_settings_work_and_hide_the_documentation()
    {
        using var certificate = new TemporaryCertificate();
        using var app = new HostedApp(Hosted(certificate.Path));
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        var token = TestContext.Current.CancellationToken;

        using var session = await client.GetAsync("/api/session", token);
        Assert.Equal(HttpStatusCode.OK, session.StatusCode);
        Assert.Contains("secure", Assert.Single(session.Headers.GetValues("Set-Cookie")), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/scalar", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/openapi/v1.json", token)).StatusCode);

        // The key starts far in the future, so the other tests never use it.
        var future = DateTimeOffset.UtcNow.AddDays(300);
        var key = app.Services.GetRequiredService<IKeyManager>().CreateNewKey(future, future.AddDays(90));
        await using var db = sql.CreateContext();
        var stored = db.DataProtectionKeys.Single(k => k.Xml!.Contains(key.KeyId.ToString())).Xml!;
        Assert.Contains("EncryptedData", stored);
    }

    [Fact]
    public async Task The_web_app_is_served_for_page_addresses_but_never_for_the_api()
    {
        var root = Directory.CreateTempSubdirectory("bugstencil-web").FullName;
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<title>App</title>", TestContext.Current.CancellationToken);
        try
        {
            using var app = _app.WithWebHostBuilder(builder => builder.UseSetting(WebHostDefaults.WebRootKey, root));
            var client = new ApiClient(app.CreateClient(new() { BaseAddress = new Uri("https://localhost") }));
            foreach (var url in new[] { "/", "/reports/5", "/r/some-token", "/apiary" })
            {
                using var page = await client.GetAsync(url);
                Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);
                Assert.Equal(url.StartsWith("/r/", StringComparison.Ordinal), page.Headers.CacheControl?.NoStore ?? false);
            }

            foreach (var url in new[] { "/api", "/api/", "/API/unknown", "/api/deep/er/path" })
            {
                await client.GetAsync(url).ExpectProblem(HttpStatusCode.NotFound, "not_found");
            }

            using var health = await client.GetAsync("/health");
            Assert.Equal("text/plain", health.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task A_method_that_an_address_does_not_support_is_named_as_such()
    {
        var client = await _app.SignInNewDeveloperAsync();
        await client.DeleteAsync("/api/projects").ExpectProblem(HttpStatusCode.MethodNotAllowed, "method_not_allowed");
        await client.PostAsync("/api/projects/not-a-guid/link").ExpectProblem(HttpStatusCode.NotFound, "not_found");
    }

    [Theory]
    [InlineData("Keys:CertificatePath", null)]
    [InlineData("App:Origin", "http://bugs.example.test")]
    [InlineData("App:Origin", "https://bugs.example.test/path")]
    [InlineData("Storage:Bucket", null)]
    public void Unsafe_hosted_settings_stop_the_start(string key, string? value)
    {
        using var certificate = new TemporaryCertificate();
        var settings = Hosted(certificate.Path);
        settings[key] = value;
        using var app = new HostedApp(settings);

        var error = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.True(error is OptionsValidationException or InvalidOperationException, error.ToString());
        Assert.Contains(key, error.Message);
    }

    [Fact]
    public void A_local_image_folder_is_refused_when_hosted()
    {
        using var certificate = new TemporaryCertificate();
        var settings = Hosted(certificate.Path);
        settings["Storage:Bucket"] = null;
        settings["Storage:LocalPath"] = Path.GetTempPath();
        using var app = new HostedApp(settings);
        Assert.Contains("development only", Assert.ThrowsAny<Exception>(() => app.CreateClient()).Message);
    }

    public void Dispose() => _app.Dispose();

    private static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "BugStencil.slnx")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }

    private Dictionary<string, string?> Hosted(string certificatePath) => new()
    {
        ["ConnectionStrings:Default"] = sql.ConnectionString,
        ["App:Origin"] = "https://bugs.example.test",
        ["Storage:Bucket"] = "test-bucket",
        ["Keys:CertificatePath"] = certificatePath,
        ["Keys:CertificatePassword"] = TemporaryCertificate.Password,
    };

    private sealed class HostedApp(Dictionary<string, string?> settings) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            foreach (var (key, value) in settings.Where(s => s.Value is not null))
            {
                builder.UseSetting(key, value);
            }
        }
    }

    private sealed class TemporaryCertificate : IDisposable
    {
        public const string Password = "test-only";

        public TemporaryCertificate()
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=BugStencil tests", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            File.WriteAllBytes(Path, certificate.Export(X509ContentType.Pfx, Password));
        }

        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{Guid.NewGuid():N}.pfx");

        public void Dispose() => File.Delete(Path);
    }
}
