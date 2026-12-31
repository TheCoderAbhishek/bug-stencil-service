namespace BugStencil.Domain.Reports;

/// <summary>Input limits from the PRD. Validators, scoring and the database schema all read these.</summary>
public static class ReportLimits
{
    public const int TitleMin = 5;
    public const int TitleMax = 120;
    public const int DescriptionMin = 5;
    public const int DescriptionMax = 2000;
    public const int PageUrlMax = 500;
    public const int StepsMin = 1;
    public const int StepsMax = 20;
    public const int StepMin = 2;
    public const int StepMax = 300;
    public const int ExpectedMin = 3;
    public const int ExpectedMax = 1500;
    public const int ActualMin = 5;
    public const int ActualMax = 1500;
    public const int DeviceTextMax = 80;
    public const int DimensionMin = 1;
    public const int DimensionMax = 32768;

    public static bool IsWithin(string? text, int min, int max) =>
        text is not null && text.Trim().Length is var length && length >= min && length <= max;
}
