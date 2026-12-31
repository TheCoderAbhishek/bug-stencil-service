namespace BugStencil.Api.Documentation;

/// <summary>Lists the accepted values of a text field in the API documentation.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
internal sealed class AllowedNamesAttribute(Type enumType) : Attribute
{
    public string[] Names { get; } = Enum.GetNames(enumType);
}
