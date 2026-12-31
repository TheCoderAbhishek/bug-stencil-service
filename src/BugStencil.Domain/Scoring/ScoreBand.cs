namespace BugStencil.Domain.Scoring;

public enum ScoreBand
{
    Incomplete,
    NeedsMoreDetails,
    Useful,
    Comprehensive,
}

public static class ScoreBands
{
    public static ScoreBand FromPoints(int points) => points switch
    {
        < 0 or > ScoreCalculator.Maximum => throw new ArgumentOutOfRangeException(nameof(points), points, null),
        < 50 => ScoreBand.Incomplete,
        < 70 => ScoreBand.NeedsMoreDetails,
        < 90 => ScoreBand.Useful,
        _ => ScoreBand.Comprehensive,
    };
}
