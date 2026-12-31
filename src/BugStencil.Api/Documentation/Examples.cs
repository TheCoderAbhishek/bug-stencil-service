using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace BugStencil.Api.Documentation;

/// <summary>Ready-to-send examples. All data is invented.</summary>
internal static class Examples
{
    private const string Report = """
        {
          "submissionId": "69a804a3-6e74-4da0-8d70-27faf85c9ed0",
          "title": "Pay button freezes",
          "description": "Cart stays open.",
          "pageUrl": "/checkout",
          "severity": "High",
          "frequency": "Always",
          "steps": ["Open cart", "Tap Pay"],
          "actual": "Button freezes.",
          "expected": "Payment page opens.",
          "environment": { "browser": "Chrome", "platform": "Android", "width": 412, "height": 915, "confirmed": true }
        }
        """;

    private const string Credentials = """{ "email": "dev@example.com", "password": "a long test phrase" }""";

    public static void Apply(OpenApiOperation operation, string? name)
    {
        var json = name switch
        {
            "Register" or "Login" => Credentials,
            "CreateProject" => """{ "name": "Acme Store" }""",
            "RenameProject" => """{ "name": "Acme Store UAT" }""",
            "ChangeStatus" => """{ "status": "InProgress", "version": "AAAAAAAAB9E=" }""",
            _ => null,
        };

        if (json is not null && operation.RequestBody?.Content is { } content)
        {
            foreach (var media in content.Values)
            {
                media.Example = JsonNode.Parse(json);
            }
        }

        if (name == "SubmitReport" && operation.RequestBody is OpenApiRequestBody body)
        {
            body.Required = true;
            body.Content = new Dictionary<string, OpenApiMediaType>
            {
                ["multipart/form-data"] = new()
                {
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Required = new HashSet<string> { "report" },
                        Properties = new Dictionary<string, IOpenApiSchema>
                        {
                            ["report"] = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Description = "The report as JSON text. Use a new submissionId for each new report.",
                                Examples = [JsonValue.Create(Report)!],
                            },
                            ["screenshot"] = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Format = "binary",
                                Description = "Optional. One PNG or JPEG image, up to 5 MiB and 12 megapixels.",
                            },
                        },
                    },
                },
            };
        }
    }
}
