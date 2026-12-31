using System.Net;
using System.Text.Json.Nodes;

namespace BugStencil.Api.Tests;

public sealed class ReportTests(SqlServer sql) : IDisposable
{
    private readonly TestApp _app = new(sql);

    [Fact]
    public async Task Filters_counts_and_pages_agree()
    {
        var owner = await _app.SignInNewDeveloperAsync();
        var acme = await owner.CreateProjectAsync("Acme");
        var north = await owner.CreateProjectAsync("Northwind");
        var acmeToken = await owner.CreateLinkAsync(acme);
        var northToken = await owner.CreateLinkAsync(north);

        var high = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            high.Add(await owner.SubmitValidAsync(acmeToken));
        }

        var low = await owner.SubmitValidAsync(acmeToken, r => r["severity"] = "Low");
        var other = await owner.SubmitValidAsync(northToken);
        await MoveAsync(owner, high[0], "InProgress");
        await MoveAsync(owner, high[1], "InProgress", "Resolved");
        await MoveAsync(owner, low, "InProgress");

        var all = await ListAsync(owner, "");
        Assert.Equal(["items", "total", "page", "pageSize", "counts"], all.Select(p => p.Key));
        Assert.Equal((7, 1, 20), ((int)all["total"]!, (int)all["page"]!, (int)all["pageSize"]!));
        Assert.Equal([other, low, high[4], high[3], high[2], high[1], high[0]], Ids(all));
        Assert.Equal(
            ["id", "reference", "projectId", "projectName", "title", "severity", "status", "score", "createdUtc"],
            all["items"]![0]!.AsObject().Select(p => p.Key));

        var page2 = await ListAsync(owner, $"?projectId={acme}&severity=High&status=Open&page=2&pageSize=2");
        Assert.Equal([high[2]], Ids(page2));
        Assert.Equal(3, (int)page2["total"]!);
        Assert.Equal("""{"open":3,"inProgress":1,"resolved":1,"closed":0}""", page2["counts"]!.ToJsonString());

        var beyond = await ListAsync(owner, "?page=2147483647&pageSize=50");
        Assert.Empty(Ids(beyond));
        Assert.Equal(7, (int)beyond["total"]!);

        var none = await ListAsync(owner, "?severity=Critical");
        Assert.Equal("""{"open":0,"inProgress":0,"resolved":0,"closed":0}""", none["counts"]!.ToJsonString());
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("page=abc", "page")]
    [InlineData("pageSize=51", "pageSize")]
    [InlineData("status=Done", "status")]
    [InlineData("severity=high", "severity")]
    [InlineData("projectId=123", "projectId")]
    public async Task Bad_filters_are_refused(string query, string field)
    {
        var owner = await _app.SignInNewDeveloperAsync();
        var problem = await owner.GetAsync($"/api/reports?{query}").ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(field, Assert.Single(problem["errors"]!.AsObject()).Key);
    }

    [Fact]
    public async Task A_status_change_is_saved_and_returns_a_new_version()
    {
        var (owner, id) = await ReportAsync();
        var before = await DetailAsync(owner, id);

        var changed = await ChangeAsync(owner, id, "InProgress", (string)before["version"]!).Expect(HttpStatusCode.OK);

        Assert.Equal("InProgress", (string)changed["status"]!);
        Assert.NotEqual((string)before["version"]!, (string)changed["version"]!);
        Assert.Equal(changed.ToJsonString(), (await DetailAsync(owner, id)).ToJsonString());
    }

    [Fact]
    public async Task A_report_can_go_through_its_whole_life_and_reopen()
    {
        var (owner, id) = await ReportAsync();
        await MoveAsync(owner, id, "InProgress", "Resolved", "Closed", "Open", "InProgress", "Resolved", "Open");
        Assert.Equal("Open", (string)(await DetailAsync(owner, id))["status"]!);
    }

    [Fact]
    public async Task A_move_that_is_not_allowed_reports_the_current_state()
    {
        var (owner, id) = await ReportAsync();
        var version = (string)(await DetailAsync(owner, id))["version"]!;
        var problem = await ChangeAsync(owner, id, "Closed", version).ExpectProblem(HttpStatusCode.Conflict, "invalid_transition");
        Assert.Equal("Open", (string)problem["currentStatus"]!);
        Assert.Equal(version, (string)problem["currentVersion"]!);
    }

    [Fact]
    public async Task Repeating_the_current_status_changes_nothing()
    {
        var (owner, id) = await ReportAsync();
        var before = await DetailAsync(owner, id);
        var after = await ChangeAsync(owner, id, "Open", (string)before["version"]!).Expect(HttpStatusCode.OK);
        Assert.Equal(before.ToJsonString(), after.ToJsonString());
    }

    [Fact]
    public async Task An_old_version_is_a_conflict_with_the_latest_state()
    {
        var (owner, id) = await ReportAsync();
        var old = (string)(await DetailAsync(owner, id))["version"]!;
        var latest = await ChangeAsync(owner, id, "InProgress", old).Expect(HttpStatusCode.OK);

        foreach (var status in new[] { "Resolved", "InProgress" })
        {
            var problem = await ChangeAsync(owner, id, status, old).ExpectProblem(HttpStatusCode.Conflict, "stale_version");
            Assert.Equal("InProgress", (string)problem["currentStatus"]!);
            Assert.Equal((string)latest["version"]!, (string)problem["currentVersion"]!);
        }
    }

    [Fact]
    public async Task Simultaneous_changes_with_one_version_save_once()
    {
        var (owner, id) = await ReportAsync();
        var version = (string)(await DetailAsync(owner, id))["version"]!;
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ChangeAsync(owner, id, "InProgress", version)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var lost in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            await Task.FromResult(lost).ExpectProblem(HttpStatusCode.Conflict, "stale_version");
        }
    }

    [Fact]
    public async Task A_status_change_needs_a_known_status_and_a_version()
    {
        var (owner, id) = await ReportAsync();
        var problem = await ChangeAsync(owner, id, "In Progress", "abc").ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(["status", "version"], problem["errors"]!.AsObject().Select(e => e.Key).Order());
    }

    [Theory]
    [InlineData("999999999")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("99999999999999999999999")]
    public async Task Unknown_reports_are_not_found(string id)
    {
        var owner = await _app.SignInNewDeveloperAsync();
        await owner.GetAsync($"/api/reports/{id}").ExpectProblem(HttpStatusCode.NotFound, "not_found");
        await owner.GetAsync($"/api/reports/{id}/image").ExpectProblem(HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_report_without_an_image_or_with_a_lost_one_is_not_found()
    {
        var owner = await _app.SignInNewDeveloperAsync();
        var token = await owner.CreateLinkAsync(await owner.CreateProjectAsync());
        var without = await owner.SubmitValidAsync(token);
        var with = await owner.SubmitValidAsync(token, image: Reports.Png);
        _app.Screenshots.Objects.Clear();

        await owner.GetAsync($"/api/reports/{without}/image").ExpectProblem(HttpStatusCode.NotFound, "not_found");
        await owner.GetAsync($"/api/reports/{with}/image").ExpectProblem(HttpStatusCode.NotFound, "not_found");
        Assert.Contains("missing from storage", _app.Logs.AllText());
    }

    public void Dispose() => _app.Dispose();

    private async Task<(ApiClient Owner, string Id)> ReportAsync()
    {
        var owner = await _app.SignInNewDeveloperAsync();
        var token = await owner.CreateLinkAsync(await owner.CreateProjectAsync());
        return (owner, await owner.SubmitValidAsync(token));
    }

    private static Task<JsonObject> DetailAsync(ApiClient client, string id) =>
        client.GetAsync($"/api/reports/{id}").Expect(HttpStatusCode.OK);

    private static Task<JsonObject> ListAsync(ApiClient client, string query) =>
        client.GetAsync($"/api/reports{query}").Expect(HttpStatusCode.OK);

    private static Task<HttpResponseMessage> ChangeAsync(ApiClient client, string id, string status, string version) =>
        client.PatchAsync($"/api/reports/{id}/status", new { status, version });

    private static async Task MoveAsync(ApiClient client, string id, params string[] statuses)
    {
        foreach (var status in statuses)
        {
            var version = (string)(await DetailAsync(client, id))["version"]!;
            await ChangeAsync(client, id, status, version).Expect(HttpStatusCode.OK);
        }
    }

    private static IEnumerable<string> Ids(JsonObject list) => list["items"]!.AsArray().Select(i => (string)i!["id"]!);
}
