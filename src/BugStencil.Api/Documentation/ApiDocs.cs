using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace BugStencil.Api.Documentation;

/// <summary>The OpenAPI document and the Scalar page that shows it.</summary>
internal static class ApiDocs
{
    public const string EnabledSetting = "ApiDocs:Enabled";
    private const string SessionScheme = "session";

    private const string Description = """
        Clients open a private link and describe a bug. Developers read the report and track its status.

        **Trying requests here.** This page adds a fresh `X-CSRF-TOKEN` header to every write, so you can press
        *Test Request* and *Send* straight away. Your own code must call `GET /api/session` first and send its token.

        **Typical order:** register, sign in, create a project, create its link, send a report with the token from
        that link, then list and open the report.

        **Errors** use `application/problem+json` with `status`, `title`, `code` and `traceId`. Validation errors add
        `errors` and `errorCodes`, keyed by field.
        """;

    /// <summary>Adds the CSRF header to writes that do not set one, as the web app does.</summary>
    private const string CsrfScript = """
        <script>
        (() => {
          const send = window.fetch.bind(window);
          window.fetch = async (input, init) => {
            const request = new Request(input, init);
            const url = new URL(request.url);
            const write = !['GET', 'HEAD', 'OPTIONS'].includes(request.method);
            if (write && url.origin === location.origin && url.pathname.startsWith('/api/') && !request.headers.get('X-CSRF-TOKEN')) {
              const session = await (await send('/api/session')).json();
              request.headers.set('X-CSRF-TOKEN', session.csrfToken);
            }
            return send(request);
          };
        })();
        </script>
        """;

    public static void AddApiDocs(this IServiceCollection services) => services.AddOpenApi(options =>
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info = new OpenApiInfo { Title = "BugStencil API", Version = "v1", Description = Description };
            document.Servers = [];
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[SessionScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Cookie,
                Name = "__Host-bugstencil-session",
                Description = "Set by POST /api/auth/login. The browser sends it for you.",
            };
            return Task.CompletedTask;
        });

        options.AddOperationTransformer((operation, context, _) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            if (metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any())
            {
                operation.Security =
                [
                    new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(SessionScheme, context.Document)] = [],
                    },
                ];
            }

            KeepRealContentTypes(operation);

            if (context.Description.HttpMethod is not ("GET" or "HEAD"))
            {
                operation.Parameters ??= [];
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = "X-CSRF-TOKEN",
                    In = ParameterLocation.Header,
                    Description = "The csrfToken from GET /api/session. This page fills it in when it is empty.",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                });
                AddCsrfFailure(operation);
            }

            Examples.Apply(operation, context.Description.ActionDescriptor.AttributeRouteInfo?.Name);
            return Task.CompletedTask;
        });

        options.AddSchemaTransformer((schema, context, _) =>
        {
            if (context.JsonTypeInfo.Type == typeof(ProblemDetails))
            {
                DescribeProblem(schema);
            }
            else if (context.JsonTypeInfo.Type.IsEnum)
            {
                schema.Type = JsonSchemaType.String;
            }

            // Request fields accept null in code only so that a missing value gets a clear validation error.
            if (context.JsonPropertyInfo?.DeclaringType.Name.EndsWith("Request", StringComparison.Ordinal) == true)
            {
                schema.Type &= ~JsonSchemaType.Null;
            }

            var allowed = context.JsonPropertyInfo?.AttributeProvider?
                .GetCustomAttributes(typeof(AllowedNamesAttribute), inherit: false)
                .OfType<AllowedNamesAttribute>().FirstOrDefault()
                ?? (context.ParameterDescription?.ParameterDescriptor
                    as Microsoft.AspNetCore.Mvc.Controllers.ControllerParameterDescriptor)?.ParameterInfo
                    .GetCustomAttributes(typeof(AllowedNamesAttribute), inherit: false)
                    .OfType<AllowedNamesAttribute>().FirstOrDefault();
            if (allowed is not null)
            {
                schema.Enum = [.. allowed.Names.Select(name => (JsonNode)name)];
            }

            return Task.CompletedTask;
        });
    });

    /// <summary>The framework lists every type it could write. This API uses one for answers and one for errors.</summary>
    private static void KeepRealContentTypes(OpenApiOperation operation)
    {
        const string json = "application/json";
        foreach (var (status, response) in operation.Responses ?? [])
        {
            if (response.Content is { } content && content.TryGetValue(json, out var body))
            {
                content.Clear();
                content[status.StartsWith('2') ? json : "application/problem+json"] = body;
            }
        }

        if (operation.RequestBody?.Content is { } request && request.TryGetValue(json, out var input))
        {
            request.Clear();
            request[json] = input;
        }
    }

    private static void AddCsrfFailure(OpenApiOperation operation)
    {
        // Every write already documents at least one error, and all errors share one body.
        var error = operation.Responses?.FirstOrDefault(r => r.Key.StartsWith('4')).Value;
        if (error is not null)
        {
            operation.Responses!["403"] = new OpenApiResponse { Description = "Forbidden", Content = error.Content };
        }
    }

    /// <summary>Lists the fields that this API adds to the standard error body.</summary>
    private static void DescribeProblem(OpenApiSchema schema)
    {
        static OpenApiSchema Text(string description) => new() { Type = JsonSchemaType.String, Description = description };
        static OpenApiSchema ByField(string description) => new()
        {
            Type = JsonSchemaType.Object,
            Description = description,
            AdditionalProperties = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Items = new OpenApiSchema { Type = JsonSchemaType.String },
            },
        };

        schema.Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
            ["title"] = Text("A short English message."),
            ["code"] = Text("A stable name for the error. Choose the message to show from this value."),
            ["traceId"] = Text("Finds this request in the server log."),
            ["errors"] = ByField("Validation errors only: messages by field, such as environment.width or steps[1]."),
            ["errorCodes"] = ByField("Validation errors only: stable codes by field."),
            ["currentStatus"] = Text("Status conflicts only: the saved status."),
            ["currentVersion"] = Text("Status conflicts only: the version to use next."),
        };
        schema.Required = new HashSet<string> { "status", "title", "code", "traceId" };
    }

    /// <summary>Publishes the document at /openapi/v1.json and the Scalar page at /scalar.</summary>
    public static void MapApiDocs(this WebApplication app)
    {
        app.MapOpenApi().AllowAnonymous();
        app.MapScalarApiReference("/scalar", options => options
            .WithTitle("BugStencil API")
            .WithDefaultHttpClient(ScalarTarget.JavaScript, ScalarClient.Fetch)
            // Keep the page local: no upload buttons, assistants, usage data or remote fonts.
            .HideDeveloperTools()
            .HideClientButton()
            .DisableAgent()
            .DisableMcp()
            .HideOpenInAiLinks()
            .DisableTelemetry()
            .DisableDefaultFonts()
            .AddHeadContent(CsrfScript)).AllowAnonymous();
    }
}
