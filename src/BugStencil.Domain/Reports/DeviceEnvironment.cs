namespace BugStencil.Domain.Reports;

/// <summary>What the reporter confirmed about their device. All values are empty when they opt out.</summary>
public sealed record DeviceEnvironment(string? Browser, string? Platform, int? Width, int? Height, bool Confirmed)
{
    public static readonly DeviceEnvironment None = new(null, null, null, null, false);

    /// <summary>True when every detail is present and the reporter confirmed them.</summary>
    public bool IsComplete =>
        Confirmed
        && ReportLimits.IsWithin(Browser, 1, ReportLimits.DeviceTextMax)
        && ReportLimits.IsWithin(Platform, 1, ReportLimits.DeviceTextMax)
        && IsDimension(Width)
        && IsDimension(Height);

    public static bool IsDimension(int? value) =>
        value is >= ReportLimits.DimensionMin and <= ReportLimits.DimensionMax;
}
