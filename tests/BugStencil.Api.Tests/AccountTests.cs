using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace BugStencil.Api.Tests;

public sealed class AccountTests(SqlServer sql) : IDisposable
{
    private readonly TestApp _app = new(sql);

    [Fact]
    public async Task A_developer_can_register_sign_in_and_sign_out()
    {
        var client = _app.CreateApiClient();
        var email = NewEmail();

        Assert.Null((await client.GetAsync("/api/session").Expect(HttpStatusCode.OK))["user"]);
        await client.RegisterAndSignInAsync(email);

        var user = (await client.GetAsync("/api/session").Expect(HttpStatusCode.OK))["user"]!;
        Assert.Equal(email, (string)user["email"]!);
        Assert.Equal(["id", "email"], user.AsObject().Select(p => p.Key));

        await client.PostAsync("/api/auth/logout").Expect(HttpStatusCode.NoContent);
        Assert.Null((await client.GetAsync("/api/session").Expect(HttpStatusCode.OK))["user"]);
        await client.GetAsync("/api/projects").ExpectProblem(HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task Registering_does_not_sign_in()
    {
        var client = await GuestAsync();
        await client.PostAsync("/api/auth/register", new { email = NewEmail(), password = ApiClient.Password })
            .Expect(HttpStatusCode.Created);
        Assert.Null((await client.GetAsync("/api/session").Expect(HttpStatusCode.OK))["user"]);
    }

    [Fact]
    public async Task Cookies_are_protected()
    {
        var client = _app.CreateApiClient();
        var email = NewEmail();
        var session = await client.GetAsync("/api/session");
        var csrf = Assert.Single(session.Headers.GetValues("Set-Cookie"));
        await client.RefreshSessionAsync();
        await client.PostAsync("/api/auth/register", new { email, password = ApiClient.Password }).Expect(HttpStatusCode.Created);
        var login = await client.PostAsync("/api/auth/login", new { email, password = ApiClient.Password });
        var auth = Assert.Single(login.Headers.GetValues("Set-Cookie"));

        Assert.StartsWith("__Host-bugstencil-csrf=", csrf);
        Assert.StartsWith("__Host-bugstencil-session=", auth);
        Assert.All([csrf, auth], cookie =>
        {
            Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task An_email_can_be_used_once_in_any_letter_case()
    {
        var client = await GuestAsync();
        var email = NewEmail();
        await client.PostAsync("/api/auth/register", new { email, password = ApiClient.Password }).Expect(HttpStatusCode.Created);
        await client.PostAsync("/api/auth/register", new { email = email.ToUpperInvariant(), password = ApiClient.Password })
            .ExpectProblem(HttpStatusCode.Conflict, "registration_unavailable");
    }

    [Fact]
    public async Task Simultaneous_sign_ups_create_one_account()
    {
        var client = await GuestAsync();
        var email = NewEmail();
        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => client.PostAsync("/api/auth/register", new { email, password = ApiClient.Password })));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Invalid_sign_up_names_each_field()
    {
        var client = await GuestAsync();
        var problem = await client.PostAsync("/api/auth/register", new { email = "nope", password = "short" })
            .ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
        Assert.NotNull(problem["errors"]!["email"]);
        Assert.Equal("length", (string)problem["errorCodes"]!["password"]![0]!);
    }

    [Fact]
    public async Task Every_failed_sign_in_looks_the_same()
    {
        var client = await GuestAsync();
        var email = NewEmail();
        await client.PostAsync("/api/auth/register", new { email, password = ApiClient.Password }).Expect(HttpStatusCode.Created);

        var wrongPassword = await SignInAsync(client, email, "not the password");
        var unknownEmail = await SignInAsync(client, NewEmail(), ApiClient.Password);
        var veryLong = await SignInAsync(client, email, new string('x', 5000));
        Assert.Equal((string)wrongPassword["title"]!, (string)unknownEmail["title"]!);
        Assert.Equal((string)wrongPassword["title"]!, (string)veryLong["title"]!);
    }

    [Fact]
    public async Task Five_failures_lock_the_account_for_15_minutes()
    {
        var client = await GuestAsync();
        var email = NewEmail();
        await client.PostAsync("/api/auth/register", new { email, password = ApiClient.Password }).Expect(HttpStatusCode.Created);
        for (var i = 0; i < 5; i++)
        {
            await SignInAsync(client, email, "not the password");
        }

        await SignInAsync(client, email, ApiClient.Password);

        await using var db = sql.CreateContext();
        var lockedUntil = db.Users.Single(u => u.Email == email).LockoutEnd!.Value;
        Assert.InRange(lockedUntil - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task A_session_ends_after_eight_hours_even_when_it_is_used()
    {
        var clock = new ShiftedClock();
        using var app = new TestApp(sql, services => services.AddSingleton<TimeProvider>(clock));
        var client = await app.SignInNewDeveloperAsync();

        for (var hour = 1; hour <= 7; hour++)
        {
            clock.Offset = TimeSpan.FromHours(hour);
            await client.GetAsync("/api/reports").Expect(HttpStatusCode.OK);
        }

        clock.Offset = TimeSpan.FromHours(8) + TimeSpan.FromMinutes(1);
        await client.GetAsync("/api/reports").ExpectProblem(HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task Sign_in_and_sign_up_are_for_guests()
    {
        var client = await _app.SignInNewDeveloperAsync();
        await client.PostAsync("/api/auth/login", new { email = "a@example.com", password = "x" })
            .ExpectProblem(HttpStatusCode.Conflict, "already_signed_in");
        await client.PostAsync("/api/auth/register", new { email = "a@example.com", password = "x" })
            .ExpectProblem(HttpStatusCode.Conflict, "already_signed_in");
    }

    [Fact]
    public async Task Writes_without_a_valid_csrf_token_are_refused()
    {
        var client = await _app.SignInNewDeveloperAsync();
        var guest = _app.CreateApiClient();
        await guest.RefreshSessionAsync();

        foreach (var token in new[] { null, "wrong", guest.Csrf })
        {
            client.Csrf = token;
            await client.PostAsync("/api/projects", new { name = "Acme" }).ExpectProblem(HttpStatusCode.Forbidden, "csrf_invalid");
        }
    }

    [Fact]
    public async Task A_token_from_before_sign_in_stops_working_after_it()
    {
        var client = await GuestAsync();
        var before = client.Csrf;
        await client.RegisterAndSignInAsync(NewEmail());
        client.Csrf = before;
        await client.PostAsync("/api/projects", new { name = "Acme" }).ExpectProblem(HttpStatusCode.Forbidden, "csrf_invalid");
    }

    [Fact]
    public async Task Unreadable_bodies_get_the_standard_error()
    {
        var client = await GuestAsync();
        Task<HttpResponseMessage> Send(string body, string type) =>
            client.SendContentAsync(HttpMethod.Post, "/api/auth/login", new StringContent(body, Encoding.UTF8, type));

        await Send("{", "application/json").ExpectProblem(HttpStatusCode.BadRequest, "malformed_request");
        await Send("", "application/json").ExpectProblem(HttpStatusCode.BadRequest, "malformed_request");
        await Send("{}", "text/plain").ExpectProblem(HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
        var wrongType = await Send("""{"email":5,"password":"x"}""", "application/json")
            .ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
        Assert.NotNull(wrongType["errors"]!["email"]);
    }

    public void Dispose() => _app.Dispose();

    private static string NewEmail() => $"dev-{Guid.NewGuid():N}@example.com";

    private static Task<System.Text.Json.Nodes.JsonObject> SignInAsync(ApiClient client, string email, string password) =>
        client.PostAsync("/api/auth/login", new { email, password })
            .ExpectProblem(HttpStatusCode.Unauthorized, "invalid_credentials");

    private async Task<ApiClient> GuestAsync()
    {
        var client = _app.CreateApiClient();
        await client.RefreshSessionAsync();
        return client;
    }

    private sealed class ShiftedClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
    }
}
