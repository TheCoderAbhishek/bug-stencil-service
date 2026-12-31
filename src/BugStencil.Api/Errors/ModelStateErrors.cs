using System.Text;
using System.Text.Json;
using BugStencil.Application.Errors;
using Microsoft.AspNetCore.Mvc;

namespace BugStencil.Api.Errors;

/// <summary>Reports JSON that cannot be read in the same shape as any other validation error.</summary>
internal static class ModelStateErrors
{
    /// <summary>For JSON bodies and query values that the framework could not bind.</summary>
    public static IActionResult ToResult(ActionContext context)
    {
        var errors = context.ModelState
            .Where(entry => entry.Value is { Errors.Count: > 0 })
            .Select(entry => ToFieldName(entry.Key))
            .Where(field => field.Length > 0)
            .Distinct()
            .Select(Unreadable)
            .ToList();

        return Problems.Result(errors.Count > 0
            ? Problems.CreateInvalid(context.HttpContext, errors)
            : Malformed(context.HttpContext));
    }

    /// <summary>For the JSON text inside a form.</summary>
    public static RequestInvalidException From(JsonException exception, string fallbackField)
    {
        var field = ToFieldName(exception.Path ?? string.Empty);
        return new RequestInvalidException([Unreadable(field.Length > 0 ? field : fallbackField)]);
    }

    private static ProblemDetails Malformed(HttpContext context)
    {
        var (code, title) = Problems.Describe(StatusCodes.Status400BadRequest);
        return Problems.Create(context, StatusCodes.Status400BadRequest, code, title);
    }

    private static FieldError Unreadable(string field) =>
        new(field, FieldCodes.InvalidFormat, "This value has the wrong type or format.");

    /// <summary>Turns "$.environment.width" or "PageSize" into the field name the client used.</summary>
    private static string ToFieldName(string key)
    {
        var path = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key == "$" ? string.Empty : key;
        var name = new StringBuilder(path);
        if (name.Length > 0)
        {
            name[0] = char.ToLowerInvariant(name[0]);
        }

        return name.ToString();
    }
}
