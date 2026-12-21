using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Navigation.Identity.Application;
using Navigation.Identity.Domain;

namespace Navigation.Identity.Infrastructure;

public sealed class TokenIssuer : ITokenIssuer
{
    public const string Issuer = "navigation.identity";
    public const string Audience = "navigation.api";

    private readonly SigningCredentials signingCredentials;

    public TokenIssuer(string privateKey)
    {
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(privateKey), out _);
        if (rsa.KeySize < 2048)
        {
            throw new InvalidOperationException("JWT signing requires at least a 2048-bit RSA key.");
        }

        this.signingCredentials = new SigningCredentials(new RsaSecurityKey(rsa.ExportParameters(true)), SecurityAlgorithms.RsaSha256);
        this.PublicKey = new RsaSecurityKey(rsa.ExportParameters(false));
    }

    public RsaSecurityKey PublicKey { get; }

    public string Issue(Session session, string role)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            IssuedAt = session.CreatedAt.UtcDateTime,
            NotBefore = session.CreatedAt.UtcDateTime,
            Expires = session.ExpiresAt.UtcDateTime,
            SigningCredentials = this.signingCredentials,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = session.UserId.ToString(),
                ["sid"] = session.Id.ToString(),
                ["jti"] = Guid.NewGuid().ToString(),
                ["role"] = role,
            },
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
