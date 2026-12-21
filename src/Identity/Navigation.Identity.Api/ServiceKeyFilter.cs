using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Navigation.Identity.Api;

internal sealed class ServiceKeyFilter : IAuthorizationFilter
{
    private readonly byte[] expectedKeyHash;

    public ServiceKeyFilter(string key)
    {
        if (key.Length < 32)
        {
            throw new InvalidOperationException("Service key must contain at least 32 characters.");
        }

        this.expectedKeyHash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var providedKey = context.HttpContext.Request.Headers["X-Service-Key"].ToString();
        var providedKeyHash = SHA256.HashData(Encoding.UTF8.GetBytes(providedKey));
        if (!CryptographicOperations.FixedTimeEquals(providedKeyHash, this.expectedKeyHash))
        {
            context.Result = new UnauthorizedResult();
        }
    }
}
