using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Navigation.Journeys.Infrastructure;

namespace Navigation.Journeys.Api;

internal static class BearerAuthentication
{
    public static void AddJourneyAuthentication(this IServiceCollection services, string address, string publicKey, string serviceKey)
    {
        var key = new JsonWebKey(publicKey);
        if (key.Kty != "RSA" || key.HasPrivateKey || key.KeySize < 2048 || string.IsNullOrEmpty(key.E))
        {
            throw new InvalidOperationException("A public RSA verification key is required.");
        }

        services.AddHttpClient<IdentitySessionClient>(client =>
        {
            client.BaseAddress = new Uri(address);
            client.Timeout = TimeSpan.FromSeconds(3);
            client.DefaultRequestHeaders.Add("X-Service-Key", serviceKey);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    IssuerSigningKey = key,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ValidateIssuer = true,
                    ValidIssuer = "navigation.identity",
                    ValidateAudience = true,
                    ValidAudience = "navigation.api",
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    RoleClaimType = "role",
                    NameClaimType = "sub",
                };
                options.Events.OnTokenValidated = ValidateSessionAsync;
                options.Events.OnChallenge = async context =>
                {
                    if (context.HttpContext.Items.ContainsKey(typeof(IdentitySessionClient)))
                    {
                        context.HandleResponse();
                        await Results.Problem(statusCode: 503, detail: "Session verification unavailable.")
                            .ExecuteAsync(context.HttpContext);
                    }
                };
            });
        services.AddAuthorization();
    }

    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId)
            || !Guid.TryParse(context.Principal?.FindFirst("sid")?.Value, out var sessionId))
        {
            context.Fail("Missing token claims.");
            return;
        }

        var client = context.HttpContext.RequestServices.GetRequiredService<IdentitySessionClient>();
        var isSessionActive = await client.IsSessionActiveAsync(userId, sessionId, context.HttpContext.RequestAborted);
        if (isSessionActive is null)
        {
            context.HttpContext.Items[typeof(IdentitySessionClient)] = true;
        }

        if (isSessionActive != true)
        {
            context.Fail("Session could not be verified.");
        }
    }
}
