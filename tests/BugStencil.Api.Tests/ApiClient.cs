using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BugStencil.Api.Tests;

/// <summary>Behaves like the web app: keeps cookies and sends the CSRF token on writes.</summary>
public sealed class ApiClient(HttpClient http)
{
    public const string Password = "a long test phrase";

    public HttpClient Http { get; } = http;

    public string? Csrf { get; set; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async Task RefreshSessionAsync()
    {
        var session = await Http.GetFromJsonAsync<JsonObject>("/api/session", Token);
        Csrf = (string)session!["csrfToken"]!;
    }

    public async Task RegisterAndSignInAsync(string email)
    {
        await RefreshSessionAsync();
        await PostAsync("/api/auth/register", new { email, password = Password }).Expect(HttpStatusCode.Created);
        await PostAsync("/api/auth/login", new { email, password = Password }).Expect(HttpStatusCode.OK);
        await RefreshSessionAsync();
    }

    public Task<HttpResponseMessage> GetAsync(string url) => Http.GetAsync(url, Token);

    public Task<HttpResponseMessage> PostAsync(string url, object? body = null) => SendAsync(HttpMethod.Post, url, body);

    public Task<HttpResponseMessage> PatchAsync(string url, object body) => SendAsync(HttpMethod.Patch, url, body);

    public Task<HttpResponseMessage> DeleteAsync(string url) => SendAsync(HttpMethod.Delete, url, null);

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body) =>
        SendContentAsync(method, url, body is null ? null : JsonContent.Create(body));

    public Task<HttpResponseMessage> SendContentAsync(HttpMethod method, string url, HttpContent? content)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        if (Csrf is not null)
        {
            request.Headers.Add("X-CSRF-TOKEN", Csrf);
        }

        return Http.SendAsync(request, Token);
    }

    public async Task<string> CreateProjectAsync(string name = "Acme Store")
    {
        var project = await PostAsync("/api/projects", new { name }).Expect(HttpStatusCode.Created);
        return (string)project["id"]!;
    }

    /// <summary>Creates or rotates the link and returns only its token.</summary>
    public async Task<string> CreateLinkAsync(string projectId)
    {
        var link = await PostAsync($"/api/projects/{projectId}/link").Expect(HttpStatusCode.OK);
        var url = (string)link["url"]!;
        Assert.StartsWith(TestApp.Origin + "/r/", url);
        return url[(TestApp.Origin.Length + 3)..];
    }

    public Task<HttpResponseMessage> SubmitAsync(string token, object report, byte[]? image = null, string fileName = "shot.png")
    {
        var form = new MultipartFormDataContent { { new StringContent(JsonSerializer.Serialize(report)), "report" } };
        if (image is not null)
        {
            var file = new ByteArrayContent(image);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, "screenshot", fileName);
        }

        return SendContentAsync(HttpMethod.Post, $"/api/intake/{token}", form);
    }

    /// <summary>Submits a valid report and returns its ID.</summary>
    public async Task<string> SubmitValidAsync(string token, Action<JsonObject>? change = null, byte[]? image = null)
    {
        var receipt = await SubmitAsync(token, Reports.Valid(change), image).Expect(HttpStatusCode.Created);
        return ((string)receipt["reference"]!)["RK-".Length..];
    }
}

public static class Reports
{
    /// <summary>The worked example from the PRD, with a new submission ID.</summary>
    public static JsonObject Valid(Action<JsonObject>? change = null)
    {
        var report = JsonNode.Parse("""
            {
              "title": "Pay button freezes", "description": "Cart stays open.",
              "pageUrl": "/checkout", "severity": "High", "frequency": "Always",
              "steps": ["Open cart", "Tap Pay"], "actual": "Button freezes.",
              "expected": "Payment page opens.",
              "environment": {"browser": "Chrome", "platform": "Android", "width": 412, "height": 915, "confirmed": true}
            }
            """)!.AsObject();
        report["submissionId"] = Guid.NewGuid().ToString();
        change?.Invoke(report);
        return report;
    }

    /// <summary>A real 2 × 2 PNG.</summary>
    public static readonly byte[] Png = CreatePng();

    private static byte[] CreatePng()
    {
        using var bitmap = new SkiaSharp.SKBitmap(2, 2);
        bitmap.Erase(SkiaSharp.SKColors.Teal);
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

public static class ResponseExtensions
{
    /// <summary>Checks the status and returns the JSON body, or an empty object when there is none.</summary>
    public static async Task<JsonObject> Expect(this Task<HttpResponseMessage> sending, HttpStatusCode status)
    {
        using var response = await sending;
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(status == response.StatusCode, $"Expected {(int)status}, got {(int)response.StatusCode}: {body}");
        return body.Length == 0 ? [] : JsonNode.Parse(body)!.AsObject();
    }

    /// <summary>Checks the shape that every error must have.</summary>
    public static async Task<JsonObject> ExpectProblem(
        this Task<HttpResponseMessage> sending, HttpStatusCode status, string code)
    {
        using var response = await sending;
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(status == response.StatusCode, $"Expected {(int)status}, got {(int)response.StatusCode}: {body}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = JsonNode.Parse(body)!.AsObject();
        Assert.Equal((int)status, (int)problem["status"]!);
        Assert.Equal(code, (string)problem["code"]!);
        Assert.NotEmpty((string)problem["title"]!);
        Assert.NotEmpty((string)problem["traceId"]!);
        Assert.DoesNotContain("   at ", body);
        return problem;
    }
}
