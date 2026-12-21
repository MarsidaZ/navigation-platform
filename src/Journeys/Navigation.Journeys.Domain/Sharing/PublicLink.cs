using System.Security.Cryptography;
using System.Text;

namespace Navigation.Journeys.Domain;

public sealed class PublicLink(Guid journeyId, string tokenHash, DateTimeOffset createdAt)
{
    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid JourneyId { get; private set; } = journeyId;

    public string TokenHash { get; private set; } = tokenHash;

    public DateTimeOffset CreatedAt { get; private set; } = createdAt;

    public DateTimeOffset? RevokedAt { get; private set; }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public void Revoke(DateTimeOffset now) => this.RevokedAt ??= now;
}
