using BugStencil.Domain.Reports;

namespace BugStencil.Domain.Scoring;

/// <summary>The facts the score depends on. Values may be missing or invalid, as in a half-filled form.</summary>
public sealed record ScoreInput(
    string? Title,
    string? Description,
    IReadOnlyList<string?>? Steps,
    string? Expected,
    string? Actual,
    bool HasScreenshot,
    DeviceEnvironment? Environment,
    Frequency Frequency);

/// <summary>One line of the scoring table.</summary>
public enum ScoreItem
{
    TitleAndDescription,
    Steps,
    Expected,
    Actual,
    Screenshot,
    Environment,
    Frequency,
}

public sealed record ScoreResult(int Points, ScoreBand Band, IReadOnlyList<ScoreItem> Missing);

/// <summary>
/// Completeness score from PRD page 5. The web app runs the same rules, and contracts/score-cases.json keeps both equal.
/// </summary>
public static class ScoreCalculator
{
    public const int Maximum = 100;

    /// <summary>Points in table order. The order also breaks ties between missing items.</summary>
    public static readonly IReadOnlyList<(ScoreItem Item, int Points)> Weights =
    [
        (ScoreItem.TitleAndDescription, 15),
        (ScoreItem.Steps, 25),
        (ScoreItem.Expected, 15),
        (ScoreItem.Actual, 15),
        (ScoreItem.Screenshot, 15),
        (ScoreItem.Environment, 10),
        (ScoreItem.Frequency, 5),
    ];

    public static ScoreResult Calculate(ScoreInput input)
    {
        var points = Weights.Where(w => IsEarned(w.Item, input)).Sum(w => w.Points);

        // OrderBy is stable, so equal weights stay in table order.
        var missing = Weights
            .Where(w => !IsEarned(w.Item, input))
            .OrderByDescending(w => w.Points)
            .Select(w => w.Item)
            .ToArray();

        return new ScoreResult(points, ScoreBands.FromPoints(points), missing);
    }

    private static bool IsEarned(ScoreItem item, ScoreInput input) => item switch
    {
        ScoreItem.TitleAndDescription =>
            ReportLimits.IsWithin(input.Title, ReportLimits.TitleMin, ReportLimits.TitleMax)
            && ReportLimits.IsWithin(input.Description, ReportLimits.DescriptionMin, ReportLimits.DescriptionMax),
        ScoreItem.Steps => AreStepsValid(input.Steps),
        ScoreItem.Expected =>
            ReportLimits.IsWithin(input.Expected, ReportLimits.ExpectedMin, ReportLimits.ExpectedMax),
        ScoreItem.Actual =>
            ReportLimits.IsWithin(input.Actual, ReportLimits.ActualMin, ReportLimits.ActualMax),
        ScoreItem.Screenshot => input.HasScreenshot,
        ScoreItem.Environment => input.Environment is { IsComplete: true },
        ScoreItem.Frequency => input.Frequency is not Frequency.Unknown,
        _ => throw new ArgumentOutOfRangeException(nameof(item), item, null),
    };

    private static bool AreStepsValid(IReadOnlyList<string?>? steps)
    {
        var retained = (steps ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
        return retained.Length is >= ReportLimits.StepsMin and <= ReportLimits.StepsMax
            && retained.All(s => ReportLimits.IsWithin(s, ReportLimits.StepMin, ReportLimits.StepMax));
    }
}
