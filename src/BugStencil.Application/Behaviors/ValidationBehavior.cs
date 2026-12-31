using System.Text;
using BugStencil.Application.Errors;
using FluentValidation;
using MediatR;

namespace BugStencil.Application.Behaviors;

/// <summary>Runs every validator for a request before its handler.</summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var errors = new List<FieldError>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);
            errors.AddRange(result.Errors.Select(e =>
                new FieldError(ToFieldName(e.PropertyName), e.ErrorCode, e.ErrorMessage)));
        }

        return errors.Count == 0 ? await next(cancellationToken) : throw new RequestInvalidException(errors);
    }

    /// <summary>Turns "Environment.Width" into "environment.width", to match the JSON the client sent.</summary>
    private static string ToFieldName(string propertyName)
    {
        var name = new StringBuilder(propertyName);
        for (var i = 0; i < name.Length; i++)
        {
            if (i == 0 || name[i - 1] == '.')
            {
                name[i] = char.ToLowerInvariant(name[i]);
            }
        }

        return name.ToString();
    }
}
