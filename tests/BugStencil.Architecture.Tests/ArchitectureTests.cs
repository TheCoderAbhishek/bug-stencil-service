using System.Reflection;
using BugStencil.Application.Abstractions;
using BugStencil.Domain.Projects;
using BugStencil.Infrastructure.Persistence;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BugStencil.Architecture.Tests;

public class ArchitectureTests
{
    private static readonly Assembly Domain = typeof(Project).Assembly;
    private static readonly Assembly Application = typeof(IAppDbContext).Assembly;
    private static readonly Assembly Infrastructure = typeof(AppDbContext).Assembly;
    private static readonly Assembly Api = typeof(Program).Assembly;

    [Fact]
    public void Domain_uses_only_the_base_library() =>
        Assert.All(References(Domain), name => Assert.StartsWith("System.", name));

    [Fact]
    public void Application_knows_only_the_domain()
    {
        var references = References(Application);
        Assert.Contains("BugStencil.Domain", references);
        Assert.DoesNotContain("BugStencil.Infrastructure", references);
        Assert.DoesNotContain("BugStencil.Api", references);
        Assert.DoesNotContain(references, name =>
            name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
            || name.StartsWith("Google.", StringComparison.Ordinal)
            || name.StartsWith("SkiaSharp", StringComparison.Ordinal)
            || name.Contains("SqlClient", StringComparison.Ordinal)
            || name.Contains("SqlServer", StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_does_not_know_the_api() =>
        Assert.DoesNotContain("BugStencil.Api", References(Infrastructure));

    [Fact]
    public void Every_handler_lives_in_the_application_layer()
    {
        Type[] kinds = [typeof(IRequestHandler<,>), typeof(IRequestHandler<>)];
        var strays = new[] { Domain, Infrastructure, Api }.SelectMany(a => a.GetTypes()).Where(t =>
            t.GetInterfaces().Any(i => i.IsGenericType && kinds.Contains(i.GetGenericTypeDefinition())));
        Assert.Empty(strays);
    }

    [Fact]
    public void Controllers_do_not_touch_the_database()
    {
        var parameters = Controllers().SelectMany(c => c.GetConstructors()).SelectMany(c => c.GetParameters());
        Assert.DoesNotContain(parameters, p =>
            typeof(IAppDbContext).IsAssignableFrom(p.ParameterType) || p.ParameterType == typeof(AppDbContext));
    }

    /// <summary>A forgotten attribute would silently open an endpoint, so each one must state its choice.</summary>
    [Fact]
    public void Every_endpoint_states_who_can_call_it()
    {
        var undecided = Controllers()
            .SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(m => !States(m) && !States(m.DeclaringType!))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");
        Assert.Empty(undecided);
    }

    [Fact]
    public void There_are_15_endpoints() => Assert.Equal(15, Controllers()
        .SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)).Count());

    private static bool States(MemberInfo member) =>
        member.IsDefined(typeof(AuthorizeAttribute)) || member.IsDefined(typeof(AllowAnonymousAttribute));

    private static IEnumerable<Type> Controllers() =>
        Api.GetTypes().Where(t => t.IsSubclassOf(typeof(ControllerBase)) && !t.IsAbstract);

    private static List<string> References(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(name => name.Name!)];
}
