using Navigation.Identity.Domain;

namespace Navigation.Identity.Application;

public interface IIdentityStore
{
    Task<Guid> RegisterAsync(string email, string password, CancellationToken cancellationToken);

    Task<Guid?> VerifyCredentialsAsync(string email, string password);

    Task<string> StartSessionAsync(Session session, CancellationToken cancellationToken);

    Task RevokeSessionAsync(Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> IsSessionActiveAsync(Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> AreAllUsersActiveAsync(Guid[] userIds, CancellationToken cancellationToken);

    Task ChangeStatusAsync(ChangeStatus command, AccountStatus status, DateTimeOffset now, CancellationToken cancellationToken);
}
