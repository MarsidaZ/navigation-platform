using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Navigation.Swagger;

internal sealed class OperationDocumentation : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        var authorization = metadata.OfType<IAuthorizeData>().ToArray();
        var responses = operation.Responses ??= new OpenApiResponses();
        var problemSchema = context.SchemaGenerator.GenerateSchema(
            typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), context.SchemaRepository);
        void AddErrorResponse(string statusCode, string description)
        {
            responses.TryAdd(statusCode, new OpenApiResponse
            {
                Description = description,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["application/problem+json"] = new OpenApiMediaType { Schema = problemSchema },
                },
            });
        }

        if (authorization.Length != 0 && !metadata.OfType<IAllowAnonymous>().Any())
        {
            operation.Security =
            [
                new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = [],
                },
            ];
            AddErrorResponse("401", "Missing, expired or revoked session.");
            if (authorization.Any(attribute => attribute.Roles == "Admin"))
            {
                AddErrorResponse("403", "Administrator role required.");
            }
        }

        if (operation.RequestBody is not null || operation.Parameters?.Any(parameter => parameter.In == ParameterLocation.Query) == true)
        {
            AddErrorResponse("400", "Invalid request. Check the field errors or detail.");
        }

        AddErrorResponse("500", "Unexpected failure. Use the correlation ID when reporting this request.");
        AddErrorResponse("503", "A required dependency is unavailable.");
        if (context.ApiDescription.RelativePath == "api/journeys" &&
            operation.RequestBody?.Content?.TryGetValue("application/json", out var media) == true &&
            media is OpenApiMediaType journey)
        {
            journey.Example = JsonNode.Parse("""
                {
                  "startLocation": "Tirana", "arrivalLocation": "Durres",
                  "startTime": "2025-05-01T08:00:00+02:00", "arrivalTime": "2025-05-01T09:00:00+02:00",
                  "transportationType": "Train", "distanceKm": 20.01
                }
                """);
        }

        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "X-Correlation-ID",
            In = ParameterLocation.Header,
            Description = "Optional trace identifier. Use ASCII letters, digits, underscores or hyphens.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = 64 },
        });

        foreach (var response in responses.Values.OfType<OpenApiResponse>())
        {
            response.Headers ??= new Dictionary<string, IOpenApiHeader>();
            response.Headers["X-Correlation-ID"] = new OpenApiHeader
            {
                Description = "Request identifier used in service and event logs.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
            };
        }

        if (context.ApiDescription.RelativePath?.StartsWith("admin/", StringComparison.Ordinal) == true &&
            responses.TryGetValue("200", out var success) && success is OpenApiResponse page)
        {
            page.Headers!["X-Total-Count"] = new OpenApiHeader
            {
                Description = "Matching rows before pagination.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.Integer },
            };
        }

        if (context.ApiDescription.RelativePath == "api/journeys" &&
            responses.TryGetValue("201", out var result) && result is OpenApiResponse created)
        {
            created.Headers!["Location"] = new OpenApiHeader
            {
                Description = "Relative path of the created journey.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
            };
        }
    }
}
