using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Navigation.Identity.Application;
using Navigation.Identity.Infrastructure;

namespace Navigation.Identity.Api;

internal static class BearerAuthentication
{
    public static void AddSessionAuthentication(this IServiceCollection services, string privateKey)
    {
        var issuer = new TokenIssuer(privateKey);
        services.AddSingleton<ITokenIssuer>(issuer);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    IssuerSigningKey = issuer.PublicKey,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ValidateIssuer = true,
                    ValidIssuer = TokenIssuer.Issuer,
                    ValidateAudience = true,
                    ValidAudience = TokenIssuer.Audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    RoleClaimType = "role",
                    NameClaimType = "sub",
                };
                options.Events.OnTokenValidated = ValidateSessionAsync;
            });
        services.AddAuthorization();
    }

    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        var services = context.HttpContext.RequestServices;
        var store = services.GetRequiredService<IIdentityStore>();
        var clock = services.GetRequiredService<TimeProvider>();
        if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId)
            || !Guid.TryParse(context.Principal?.FindFirst("sid")?.Value, out var sessionId)
            || !await store.IsSessionActiveAsync(userId, sessionId, clock.GetUtcNow(), context.HttpContext.RequestAborted))
        {
            context.Fail("Invalid or revoked session.");
        }
    }
}
