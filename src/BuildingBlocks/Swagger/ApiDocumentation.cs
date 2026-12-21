using Microsoft.OpenApi;

namespace Navigation.Swagger;

internal static class ApiDocumentation
{
    public static void AddApiDocumentation(this WebApplicationBuilder builder, string service)
    {
        builder.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = $"Navigation Platform | {service}",
                Version = "v1",
                Description = "Use the gateway for all requests. Register and log in through Identity. " +
                    "Enter the access token in Authorize. Health probes are GET /healthz and GET /readyz.",
            });
            options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, builder.Environment.ApplicationName + ".xml"));
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Use the accessToken from POST /api/auth/login without the Bearer prefix.",
            });
            options.OperationFilter<OperationDocumentation>();
        });
    }

    public static void UseApiDocumentation(this WebApplication app, string service)
    {
        var prefix = $"swagger/{service}";
        app.UseSwagger(options => options.RouteTemplate = prefix + "/{documentName}/swagger.json");
        app.UseSwaggerUI(options =>
        {
            options.RoutePrefix = prefix;
            options.SwaggerEndpoint("./v1/swagger.json", $"Navigation {service}");
            options.DocumentTitle = $"Navigation | {service}";
            options.ConfigObject.ValidatorUrl = null;
        });
    }
}
