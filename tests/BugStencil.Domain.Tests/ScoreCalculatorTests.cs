using System.Text.Json;
using System.Text.Json.Serialization;
using BugStencil.Domain.Reports;
using BugStencil.Domain.Scoring;

namespace BugStencil.Domain.Tests;

public class ScoreCalculatorTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly ScoreCase[] Cases = Load();

    public static TheoryData<string> CaseNames => [.. Cases.Select(c => c.Name)];

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Shared_case_gives_the_agreed_score(string name)
    {
        var example = Cases.Single(c => c.Name == name);

        var result = ScoreCalculator.Calculate(example.Input);

        Assert.Equal(example.Expected.Score, result.Points);
        Assert.Equal(example.Expected.Band, result.Band);
        Assert.Equal(example.Expected.Missing, result.Missing);
    }

    [Fact]
    public void Shared_cases_cover_every_required_score() =>
        Assert.Superset(new HashSet<int> { 0, 55, 70, 85, 100 }, Cases.Select(c => c.Expected.Score).ToHashSet());

    [Fact]
    public void Weights_add_up_to_100() => Assert.Equal(100, ScoreCalculator.Weights.Sum(w => w.Points));

    [Theory]
    [InlineData(0, ScoreBand.Incomplete)]
    [InlineData(49, ScoreBand.Incomplete)]
    [InlineData(50, ScoreBand.NeedsMoreDetails)]
    [InlineData(69, ScoreBand.NeedsMoreDetails)]
    [InlineData(70, ScoreBand.Useful)]
    [InlineData(89, ScoreBand.Useful)]
    [InlineData(90, ScoreBand.Comprehensive)]
    [InlineData(100, ScoreBand.Comprehensive)]
    public void Band_edges_are_exact(int points, ScoreBand band) => Assert.Equal(band, ScoreBands.FromPoints(points));

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Points_outside_the_scale_are_refused(int points) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ScoreBands.FromPoints(points));

    [Fact]
    public void Submitted_report_stores_the_calculated_score()
    {
        var content = new ReportContent(
            "Pay button freezes", "Cart stays open.", "/checkout", ["Open cart", "Tap Pay"], "Payment page opens.",
            "Button freezes.", Severity.High, Frequency.Always, new DeviceEnvironment("Chrome", "Android", 412, 915, true));

        var without = BugReport.Submit(Guid.NewGuid(), Guid.NewGuid(), content, null, DateTime.UtcNow);
        var with = BugReport.Submit(
            Guid.NewGuid(), Guid.NewGuid(), content, Screenshot.Create("k", "image/png", 1), DateTime.UtcNow);

        Assert.Equal(85, without.Score);
        Assert.Equal(100, with.Score);
    }

    private static ScoreCase[] Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "contracts", "score-cases.json");
        return JsonSerializer.Deserialize<ScoreFile>(File.ReadAllText(path), Json)!.Cases;
    }

    private sealed record ScoreFile(ScoreCase[] Cases);

    private sealed record ScoreCase(string Name, ScoreInput Input, ExpectedScore Expected);

    private sealed record ExpectedScore(int Score, ScoreBand Band, ScoreItem[] Missing);
}
