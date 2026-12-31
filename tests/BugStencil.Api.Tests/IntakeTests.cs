using System.Data.Common;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BugStencil.Api.Tests;

public sealed class IntakeTests(SqlServer sql) : IDisposable
{
    private readonly TestApp _app = new(sql);

    [Fact]
    public async Task The_worked_example_scores_85_and_is_visible_to_its_owner()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);

        var receipt = await visitor.SubmitAsync(token, Reports.Valid(r => r["pageUrl"] = "/checkout?card=1#x"))
            .Expect(HttpStatusCode.Created);
        Assert.Equal(["reference", "score"], receipt.Select(p => p.Key));
        Assert.Equal(85, (int)receipt["score"]!);

        var id = ((string)receipt["reference"]!)[3..];
        var detail = await owner.GetAsync($"/api/reports/{id}").Expect(HttpStatusCode.OK);
        Assert.Equal(id, (string)detail["id"]!);
        Assert.Equal("/checkout", (string)detail["pageUrl"]!);
        Assert.Equal("""["Open cart","Tap Pay"]""", detail["steps"]!.ToJsonString());
        Assert.Equal(
            """{"browser":"Chrome","platform":"Android","width":412,"height":915,"confirmed":true}""",
            detail["environment"]!.ToJsonString());
        Assert.Equal("Open", (string)detail["status"]!);
        Assert.False((bool)detail["hasScreenshot"]!);
        Assert.Null(detail["submissionId"]);
    }

    [Fact]
    public async Task A_screenshot_raises_the_score_to_100_and_only_the_owner_can_open_it()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var id = await visitor.SubmitValidAsync(token, image: Reports.Png);

        var detail = await owner.GetAsync($"/api/reports/{id}").Expect(HttpStatusCode.OK);
        Assert.Equal(100, (int)detail["score"]!);
        Assert.True((bool)detail["hasScreenshot"]!);

        using var image = await owner.GetAsync($"/api/reports/{id}/image");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.True(image.Headers.CacheControl!.NoStore);
        Assert.Equal("nosniff", Assert.Single(image.Headers.GetValues("X-Content-Type-Options")));
        var bytes = await image.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Assert.Single(_app.Screenshots.Objects).Value, bytes);

        await visitor.GetAsync($"/api/reports/{id}/image").ExpectProblem(HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task Stored_image_details_reveal_nothing_about_the_upload()
    {
        var (_, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var response = await visitor.SubmitAsync(token, Reports.Valid(), Reports.Png, "john-passport.png").Expect(HttpStatusCode.Created);

        var id = long.Parse(((string)response["reference"]!)[3..]);
        await using var db = sql.CreateContext();
        var saved = (await db.Reports.Include(r => r.Screenshot).SingleAsync(r => r.Id == id, TestContext.Current.CancellationToken)).Screenshot!;
        Assert.Matches("^screenshots/[0-9a-f]{64}\\.png$", saved.ObjectKey);
        Assert.Equal(_app.Screenshots.Objects[saved.ObjectKey].Length, saved.ByteCount);
    }

    [Fact]
    public async Task Repeating_a_submission_returns_the_first_receipt()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var report = Reports.Valid();

        var first = await visitor.SubmitAsync(token, report, Reports.Png).Expect(HttpStatusCode.Created);
        var second = await visitor.SubmitAsync(token, report, Reports.Png).Expect(HttpStatusCode.OK);

        Assert.Equal(first.ToJsonString(), second.ToJsonString());
        Assert.Single(_app.Screenshots.Objects);
        Assert.Equal(1, (int)(await owner.GetAsync("/api/reports").Expect(HttpStatusCode.OK))["total"]!);
    }

    [Fact]
    public async Task Simultaneous_retries_create_one_report_and_one_image()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var report = Reports.Valid();

        // Every request passes the first duplicate check before any of them can save.
        var ready = new CountdownEvent(8);
        _app.Screenshots.BeforeSave = () => Task.Run(() =>
        {
            ready.Signal();
            ready.Wait(TimeSpan.FromSeconds(20));
        });

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => visitor.SubmitAsync(token, report, Reports.Png)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var receipts = await Task.WhenAll(responses.Select(r => r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
        Assert.Single(receipts.Distinct());

        var item = Assert.Single((await owner.GetAsync("/api/reports").Expect(HttpStatusCode.OK))["items"]!.AsArray())!;
        Assert.Single(_app.Screenshots.Objects);
        using var image = await owner.GetAsync($"/api/reports/{item["id"]}/image");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
    }

    [Fact]
    public async Task The_same_submission_id_can_be_used_in_another_project()
    {
        var (_, first) = await LinkAsync(_app);
        var (_, second) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var report = Reports.Valid();
        await visitor.SubmitAsync(first, report).Expect(HttpStatusCode.Created);
        await visitor.SubmitAsync(second, report).Expect(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_score_or_status_sent_by_the_client_is_ignored()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var id = await visitor.SubmitValidAsync(token, r =>
        {
            r["score"] = 100;
            r["status"] = "Closed";
            r["hasScreenshot"] = true;
            r.Remove("expected");
            r.Remove("environment");
            r["frequency"] = "Unknown";
        });

        var detail = await owner.GetAsync($"/api/reports/{id}").Expect(HttpStatusCode.OK);
        Assert.Equal(55, (int)detail["score"]!);
        Assert.Equal("Open", (string)detail["status"]!);
        Assert.Equal(
            """{"browser":null,"platform":null,"width":null,"height":null,"confirmed":false}""",
            detail["environment"]!.ToJsonString());
    }

    [Fact]
    public async Task Text_in_any_language_is_kept_exactly()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var id = await visitor.SubmitValidAsync(token, r =>
        {
            r["title"] = "भुगतान बटन 支払い 🐞 <b>";
            r["steps"] = new JsonArray("  カートを開く ", "", "ادفع \"الآن\"");
        });
        var detail = await owner.GetAsync($"/api/reports/{id}").Expect(HttpStatusCode.OK);
        Assert.Equal("भुगतान बटन 支払い 🐞 <b>", (string)detail["title"]!);
        Assert.Equal(["カートを開く", "ادفع \"الآن\""], detail["steps"]!.AsArray().Select(s => (string)s!));
    }

    [Fact]
    public async Task Missing_answers_are_named_with_the_fields_the_client_sent()
    {
        var (_, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var problem = await visitor.SubmitAsync(token, Reports.Valid(r =>
        {
            r.Remove("title");
            r["steps"] = new JsonArray("Open cart", "x");
            r["environment"]!["width"] = 0;
        })).ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");

        Assert.Equal(["environment.width", "steps[1]", "title"], problem["errors"]!.AsObject().Select(e => e.Key).Order());
        Assert.Equal("required", (string)problem["errorCodes"]!["title"]![0]!);
    }

    [Theory]
    [InlineData("severity", "\"Urgent\"", "severity")]
    [InlineData("severity", "2", "severity")]
    [InlineData("submissionId", "\"abc\"", "submissionId")]
    [InlineData("steps", "\"Open cart\"", "steps")]
    [InlineData("steps", "[\"Open cart\", 5]", "steps[1]")]
    [InlineData("environment", "{\"width\":\"412\"}", "environment.width")]
    [InlineData("environment", "{\"width\":412.5}", "environment.width")]
    [InlineData("pageUrl", "\"http://example.com\"", "pageUrl")]
    public async Task Wrong_types_and_values_point_at_the_field(string field, string json, string expected)
    {
        var (_, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var problem = await visitor.SubmitAsync(token, Reports.Valid(r => r[field] = JsonNode.Parse(json)))
            .ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(expected, Assert.Single(problem["errors"]!.AsObject()).Key);
    }

    [Fact]
    public async Task Unusable_requests_get_a_clear_answer()
    {
        var (_, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        Task<HttpResponseMessage> Send(HttpContent content) =>
            visitor.SendContentAsync(HttpMethod.Post, $"/api/intake/{token}", content);

        await Send(new StringContent("{}", Encoding.UTF8, "application/json"))
            .ExpectProblem(HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
        var missing = await Send(new MultipartFormDataContent { { new StringContent("x"), "other" } })
            .ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
        Assert.NotNull(missing["errors"]!["report"]);
        foreach (var text in new[] { "not json", "null", "[]" })
        {
            await Send(new MultipartFormDataContent { { new StringContent(text), "report" } })
                .ExpectProblem(HttpStatusCode.BadRequest, "validation_failed");
        }

        var broken = new ByteArrayContent("--b\r\nbroken"u8.ToArray());
        broken.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=b");
        await Send(broken).ExpectProblem(HttpStatusCode.BadRequest, "malformed_request");
    }

    [Fact]
    public async Task Bad_files_are_refused_and_nothing_is_kept()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        byte[] oversizeJpeg = [0xFF, 0xD8, 0xFF, .. new byte[5 * 1024 * 1024]];

        var html = await visitor.SubmitAsync(token, Reports.Valid(), "<html><script>1</script>"u8.ToArray(), "photo.png")
            .ExpectProblem(HttpStatusCode.UnsupportedMediaType, "screenshot_type_unsupported");
        Assert.NotNull(html["errors"]!["screenshot"]);
        await visitor.SubmitAsync(token, Reports.Valid(), oversizeJpeg).ExpectProblem(HttpStatusCode.RequestEntityTooLarge, "screenshot_too_large");
        await visitor.SubmitAsync(token, Reports.Valid(), new byte[7 * 1024 * 1024]).ExpectProblem(HttpStatusCode.RequestEntityTooLarge, "request_too_large");
        await visitor.SubmitAsync(token, Reports.Valid(), Reports.Png[..20]).ExpectProblem(HttpStatusCode.BadRequest, "screenshot_unreadable");
        await visitor.SubmitAsync(token, Reports.Valid(), []).ExpectProblem(HttpStatusCode.UnsupportedMediaType, "screenshot_type_unsupported");

        Assert.Empty(_app.Screenshots.Objects);
        Assert.Equal(0, (int)(await owner.GetAsync("/api/reports").Expect(HttpStatusCode.OK))["total"]!);
    }

    [Fact]
    public async Task Sending_needs_a_csrf_token_even_without_an_account()
    {
        var (_, token) = await LinkAsync(_app);
        await _app.CreateApiClient().SubmitAsync(token, Reports.Valid()).ExpectProblem(HttpStatusCode.Forbidden, "csrf_invalid");
    }

    [Fact]
    public async Task The_eleventh_submission_in_a_minute_must_wait()
    {
        var (_, token) = await LinkAsync(_app);
        var (_, otherToken) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        for (var i = 0; i < 10; i++)
        {
            await visitor.SubmitAsync(token, Reports.Valid()).Expect(HttpStatusCode.Created);
        }

        using var response = await visitor.SubmitAsync(token, Reports.Valid());
        Assert.InRange(response.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
        await Task.FromResult(response).ExpectProblem(HttpStatusCode.TooManyRequests, "rate_limited");

        await visitor.SubmitAsync(otherToken, Reports.Valid()).Expect(HttpStatusCode.Created);
        await visitor.GetAsync($"/api/intake/{token}").Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_link_disabled_during_the_upload_leaves_no_report_and_no_image()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        var project = (await owner.Http.GetStringAsync("/api/projects", TestContext.Current.CancellationToken));
        var projectId = (string)JsonNode.Parse(project)![0]!["id"]!;
        _app.Screenshots.BeforeSave = () => owner.DeleteAsync($"/api/projects/{projectId}/link").Expect(HttpStatusCode.NoContent);

        await visitor.SubmitAsync(token, Reports.Valid(), Reports.Png).ExpectProblem(HttpStatusCode.NotFound, "link_unavailable");

        Assert.Empty(_app.Screenshots.Objects);
        Assert.Equal(0, (int)(await owner.GetAsync("/api/reports").Expect(HttpStatusCode.OK))["total"]!);
    }

    [Fact]
    public async Task A_database_failure_after_the_upload_removes_the_image_and_a_retry_works()
    {
        var fault = new FailReportInserts();
        using var app = WithFault(fault);
        var (_, token) = await LinkAsync(app);
        var visitor = await VisitorAsync(app);
        var report = Reports.Valid();

        fault.Active = true;
        await visitor.SubmitAsync(token, report, Reports.Png).ExpectProblem(HttpStatusCode.ServiceUnavailable, "dependency_unavailable");
        Assert.Empty(app.Screenshots.Objects);

        fault.Active = false;
        await visitor.SubmitAsync(token, report, Reports.Png).Expect(HttpStatusCode.Created);
        Assert.Single(app.Screenshots.Objects);
    }

    [Fact]
    public async Task A_lost_commit_reply_keeps_the_image_of_the_saved_report()
    {
        var fault = new LoseCommitReply();
        using var app = WithFault(fault);
        var (owner, token) = await LinkAsync(app);
        var visitor = await VisitorAsync(app);
        var report = Reports.Valid();

        fault.Active = true;
        await visitor.SubmitAsync(token, report, Reports.Png).ExpectProblem(HttpStatusCode.ServiceUnavailable, "dependency_unavailable");
        fault.Active = false;

        var receipt = await visitor.SubmitAsync(token, report, Reports.Png).Expect(HttpStatusCode.OK);
        using var image = await owner.GetAsync($"/api/reports/{((string)receipt["reference"]!)[3..]}/image");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Single(app.Screenshots.Objects);
    }

    [Fact]
    public async Task A_failed_cleanup_is_logged_for_review()
    {
        var fault = new FailReportInserts();
        using var app = WithFault(fault);
        var (_, token) = await LinkAsync(app);
        var visitor = await VisitorAsync(app);
        fault.Active = true;
        app.Screenshots.FailDeletes = true;

        await visitor.SubmitAsync(token, Reports.Valid(), Reports.Png).ExpectProblem(HttpStatusCode.ServiceUnavailable, "dependency_unavailable");

        Assert.Contains($"Screenshot \"{Assert.Single(app.Screenshots.Objects).Key}\" may be left", app.Logs.AllText());
    }

    [Fact]
    public async Task A_storage_failure_is_a_503_and_saves_nothing()
    {
        var (owner, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        _app.Screenshots.FailSaves = true;
        await visitor.SubmitAsync(token, Reports.Valid(), Reports.Png).ExpectProblem(HttpStatusCode.ServiceUnavailable, "dependency_unavailable");
        Assert.Equal(0, (int)(await owner.GetAsync("/api/reports").Expect(HttpStatusCode.OK))["total"]!);
    }

    [Fact]
    public async Task Link_tokens_never_reach_the_logs()
    {
        var (_, token) = await LinkAsync(_app);
        var visitor = await VisitorAsync(_app);
        await visitor.GetAsync($"/api/intake/{token}").Expect(HttpStatusCode.OK);
        await visitor.GetAsync($"/r/{token}");
        _app.Screenshots.FailSaves = true;
        await visitor.SubmitAsync(token, Reports.Valid(), Reports.Png).ExpectProblem(HttpStatusCode.ServiceUnavailable, "dependency_unavailable");

        var logs = _app.Logs.AllText();
        Assert.Contains("api/intake/{token}", logs);
        Assert.DoesNotContain(token, logs);
        Assert.DoesNotContain("Pay button freezes", logs);
    }

    public void Dispose() => _app.Dispose();

    private static async Task<(ApiClient Owner, string Token)> LinkAsync(TestApp app)
    {
        var owner = await app.SignInNewDeveloperAsync();
        return (owner, await owner.CreateLinkAsync(await owner.CreateProjectAsync()));
    }

    private static async Task<ApiClient> VisitorAsync(TestApp app)
    {
        var client = app.CreateApiClient();
        await client.RefreshSessionAsync();
        return client;
    }

    private TestApp WithFault(IInterceptor fault) => new(sql, services =>
        services.ConfigureDbContext<Infrastructure.Persistence.AppDbContext>(options => options.AddInterceptors(fault)));

    private static Exception RealSqlError()
    {
        try
        {
            using var connection = new SqlConnection("Server=127.0.0.1,1;Connect Timeout=1;Encrypt=false");
            connection.Open();
            throw new InvalidOperationException("The connection should have failed.");
        }
        catch (SqlException exception)
        {
            return exception;
        }
    }

    private sealed class FailReportInserts : DbCommandInterceptor
    {
        public bool Active { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            Active && command.CommandText.Contains("INSERT INTO [BugReports]", StringComparison.Ordinal)
                ? throw RealSqlError()
                : base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    private sealed class LoseCommitReply : DbTransactionInterceptor
    {
        public bool Active { get; set; }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default) =>
            Active ? throw RealSqlError() : Task.CompletedTask;
    }
}
