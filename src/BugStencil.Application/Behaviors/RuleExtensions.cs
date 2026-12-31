using BugStencil.Application.Errors;
using BugStencil.Domain.Reports;
using FluentValidation;

namespace BugStencil.Application.Behaviors;

/// <summary>Shared validation rules. Lengths are always measured after trimming.</summary>
internal static class RuleExtensions
{
    public static IRuleBuilderOptions<T, string?> RequiredText<T>(
        this IRuleBuilderInitial<T, string?> rule, string label, int min, int max) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(text => !string.IsNullOrWhiteSpace(text))
            .WithErrorCode(FieldCodes.Required).WithMessage($"{label} is required.")
            .Must(text => ReportLimits.IsWithin(text, min, max))
            .WithErrorCode(FieldCodes.Length).WithMessage($"{label} must have {min} to {max} characters.");

    public static IRuleBuilderOptions<T, string?> OptionalText<T>(
        this IRuleBuilder<T, string?> rule, string label, int min, int max) =>
        rule.Must(text => string.IsNullOrWhiteSpace(text) || ReportLimits.IsWithin(text, min, max))
            .WithErrorCode(FieldCodes.Length).WithMessage($"{label} must have {min} to {max} characters.");

    /// <summary>Accepts only the exact names of an enum. Numbers and other spellings are rejected.</summary>
    public static IRuleBuilderOptions<T, string?> RequiredName<T, TEnum>(
        this IRuleBuilderInitial<T, string?> rule, string label)
        where TEnum : struct, Enum =>
        rule.Cascade(CascadeMode.Stop)
            .Must(value => !string.IsNullOrEmpty(value))
            .WithErrorCode(FieldCodes.Required).WithMessage($"{label} is required.")
            .Must(value => EnumNames.TryParse<TEnum>(value, out _))
            .WithErrorCode(FieldCodes.NotAllowed).WithMessage($"{label} must be one of: {EnumNames.List<TEnum>()}.");

    public static IRuleBuilderOptions<T, string?> OptionalName<T, TEnum>(
        this IRuleBuilder<T, string?> rule, string label)
        where TEnum : struct, Enum =>
        rule.Must(value => value is null || EnumNames.TryParse<TEnum>(value, out _))
            .WithErrorCode(FieldCodes.NotAllowed).WithMessage($"{label} must be one of: {EnumNames.List<TEnum>()}.");
}

public static class EnumNames
{
    public static bool TryParse<TEnum>(string? text, out TEnum value)
        where TEnum : struct, Enum
    {
        value = default;
        return text is not null
            && Enum.GetNames<TEnum>().Contains(text, StringComparer.Ordinal)
            && Enum.TryParse(text, out value);
    }

    /// <summary>Reads a value that a validator has already accepted.</summary>
    public static TEnum Parse<TEnum>(string? text)
        where TEnum : struct, Enum =>
        TryParse<TEnum>(text, out var value) ? value : throw new ArgumentException($"Unknown {typeof(TEnum).Name}.", nameof(text));

    public static string List<TEnum>()
        where TEnum : struct, Enum => string.Join(", ", Enum.GetNames<TEnum>());
}
