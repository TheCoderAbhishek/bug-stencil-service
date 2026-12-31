using System.Net;
using System.Text.Json.Nodes;

namespace BugStencil.Api.Tests;

public sealed class ProjectTests(SqlServer sql) : IDisposable
{
    private readonly TestApp _app = new(sql);

    [Fact]
    public async Task A_project_can_be_created_renamed_and_listed()
    {
        var client = await _app.SignInNewDeveloperAsync();
        var created = await client.PostAsync("/api/projects", new { name = "  Acme Store " }).Expect(HttpStatusCode.Created);
        Assert.Equal(["id", "name", "linkEnabled", "createdUtc"], created.Select(p => p.Key));
        Assert.Equal("Acme Store", (string)created["name"]!);
        Assert.False((bool)created["linkEnabled"]!);
        Assert.EndsWith("Z", (string)created["createdUtc"]!);

        var renamed = await client.PatchAsync($"/api/projects/{created["id"]}", new { name = "Acme UAT" }).Expect(HttpStatusCode.OK);
        Assert.Equal("Acme UAT", (string)renamed["name"]!);
        Assert.Equal((string)created["createdUtc"]!, (string)renamed["createdUtc"]!);

        await client.CreateProjectAsync("Second");
        Assert.Equal(["Second", "Acme UAT"], (await ListAsync(client)).Select(p => (string)p!["name"]!));
    }

    [Fact]
    public async Task Names_are_checked()
    {
        var client = await _app.SignInNewDeveloperAsync();
        var id = await client.CreateProjectAsync();
        foreach (var name in new[] { null, "  ", new string('a', 101) })
        {
            await client.PostAsync("/api/projects", new { name }).ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
            await client.PatchAsync($"/api/projects/{id}", new { name })
                .ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
        }
    }

    [Fact]
    public async Task Rotating_and_disabling_stops_the_old_link_for_reading_and_sending()
    {
        var client = await _app.SignInNewDeveloperAsync();
        var visitor = _app.CreateApiClient();
        await visitor.RefreshSessionAsync();
        var project = await client.CreateProjectAsync("Acme Store");
        var first = await client.CreateLinkAsync(project);
        var reportId = await visitor.SubmitValidAsync(first);

        var intake = await visitor.GetAsync($"/api/intake/{first}").Expect(HttpStatusCode.OK);
        Assert.Equal("""{"projectName":"Acme Store"}""", intake.ToJsonString());

        var second = await client.CreateLinkAsync(project);
        await ExpectDeadAsync(visitor, first);
        await visitor.GetAsync($"/api/intake/{second}").Expect(HttpStatusCode.OK);
        Assert.True((bool)(await ListAsync(client))[0]!["linkEnabled"]!);

        await client.DeleteAsync($"/api/projects/{project}/link").Expect(HttpStatusCode.NoContent);
        await client.DeleteAsync($"/api/projects/{project}/link").Expect(HttpStatusCode.NoContent);
        await ExpectDeadAsync(visitor, second);
        Assert.False((bool)(await ListAsync(client))[0]!["linkEnabled"]!);

        await client.GetAsync($"/api/reports/{reportId}").Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_a_hash_of_the_link_is_stored()
    {
        var client = await _app.SignInNewDeveloperAsync();
        var project = Guid.Parse(await client.CreateProjectAsync());
        var token = await client.CreateLinkAsync(project.ToString());

        await using var db = sql.CreateContext();
        var hash = db.Projects.Single(p => p.Id == project).LinkHash!;
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(System.Buffers.Text.Base64Url.DecodeFromChars(token)), hash);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("%2e%2e%2f")]
    public Task Made_up_links_are_not_available(string token) =>
        _app.CreateApiClient().GetAsync($"/api/intake/{token}").ExpectProblem(HttpStatusCode.NotFound, "link_unavailable");

    [Fact]
    public async Task Another_developer_cannot_see_or_change_anything()
    {
        var owner = await _app.SignInNewDeveloperAsync();
        var project = await owner.CreateProjectAsync("Private");
        var token = await owner.CreateLinkAsync(project);
        var report = await owner.SubmitValidAsync(token, image: Reports.Png);
        var version = (string)(await owner.GetAsync($"/api/reports/{report}").Expect(HttpStatusCode.OK))["version"]!;

        var other = await _app.SignInNewDeveloperAsync();
        Assert.Empty(await ListAsync(other));
        var list = await other.GetAsync($"/api/reports?projectId={project}").Expect(HttpStatusCode.OK);
        Assert.Equal(0, (int)list["total"]!);
        Assert.Equal(0, (int)list["counts"]!["open"]!);

        await other.PatchAsync($"/api/projects/{project}", new { name = "Mine" }).ExpectProblem(HttpStatusCode.NotFound, "not_found");
        await other.PostAsync($"/api/projects/{project}/link").ExpectProblem(HttpStatusCode.NotFound, "not_found");
        await other.DeleteAsync($"/api/projects/{project}/link").ExpectProblem(HttpStatusCode.NotFound, "not_found");
        await other.GetAsync($"/api/reports/{report}").ExpectProblem(HttpStatusCode.NotFound, "not_found");
        await other.GetAsync($"/api/reports/{report}/image").ExpectProblem(HttpStatusCode.NotFound, "not_found");
        await other.PatchAsync($"/api/reports/{report}/status", new { status = "InProgress", version })
            .ExpectProblem(HttpStatusCode.NotFound, "not_found");

        var unchanged = (await ListAsync(owner))[0]!;
        Assert.Equal("Private", (string)unchanged["name"]!);
        await _app.CreateApiClient().GetAsync($"/api/intake/{token}").Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Private_routes_need_a_session()
    {
        var guest = _app.CreateApiClient();
        await guest.RefreshSessionAsync();
        var id = Guid.NewGuid();
        (HttpMethod Method, string Url)[] routes =
        [
            (HttpMethod.Post, "/api/auth/logout"),
            (HttpMethod.Get, "/api/projects"),
            (HttpMethod.Post, "/api/projects"),
            (HttpMethod.Patch, $"/api/projects/{id}"),
            (HttpMethod.Post, $"/api/projects/{id}/link"),
            (HttpMethod.Delete, $"/api/projects/{id}/link"),
            (HttpMethod.Get, "/api/reports"),
            (HttpMethod.Get, "/api/reports/1"),
            (HttpMethod.Patch, "/api/reports/1/status"),
            (HttpMethod.Get, "/api/reports/1/image"),
        ];
        foreach (var (method, url) in routes)
        {
            await guest.SendAsync(method, url, null).ExpectProblem(HttpStatusCode.Unauthorized, "authentication_required");
        }
    }

    public void Dispose() => _app.Dispose();

    private static async Task ExpectDeadAsync(ApiClient visitor, string token)
    {
        await visitor.GetAsync($"/api/intake/{token}").ExpectProblem(HttpStatusCode.NotFound, "link_unavailable");
        await visitor.SubmitAsync(token, Reports.Valid()).ExpectProblem(HttpStatusCode.NotFound, "link_unavailable");
    }

    private static async Task<JsonArray> ListAsync(ApiClient client)
    {
        using var response = await client.GetAsync("/api/projects");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsArray();
    }
}
