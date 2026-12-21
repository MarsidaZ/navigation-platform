using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Navigation.Identity.Api;

internal sealed class ServiceKeyFilter : IAuthorizationFilter
{
    private readonly byte[] expected;

    public ServiceKeyFilter(string key)
    {
        if (key.Length < 32)
        {
            throw new InvalidOperationException("Service key must contain at least 32 characters.");
        }

        this.expected = SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var header = context.HttpContext.Request.Headers["X-Service-Key"].ToString();
        var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(header));
        if (!CryptographicOperations.FixedTimeEquals(supplied, this.expected))
        {
            context.Result = new UnauthorizedResult();
        }
    }
}
