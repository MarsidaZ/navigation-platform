using FluentValidation;
using MediatR;
using Navigation.Identity.Domain;

namespace Navigation.Identity.Application;

public sealed class AccountHandlers(
    IIdentityStore store,
    ITokenIssuer tokenIssuer,
    CredentialsValidator validator,
    TimeProvider clock) :
    IRequestHandler<Register, Guid>,
    IRequestHandler<Login, LoginResult>,
    IRequestHandler<Logout>,
    IRequestHandler<ChangeStatus>
{
    public async Task<Guid> Handle(Register request, CancellationToken cancellationToken)
    {
        var credentials = request.Credentials;
        await validator.ValidateAndThrowAsync(credentials, cancellationToken);
        return await store.RegisterAsync(credentials.Email.Trim(), credentials.Password, cancellationToken);
    }

    public async Task<LoginResult> Handle(Login request, CancellationToken cancellationToken)
    {
        var credentials = request.Credentials;
        await validator.ValidateAndThrowAsync(credentials, cancellationToken);
        var userId = await store.VerifyCredentialsAsync(credentials.Email.Trim(), credentials.Password)
            ?? throw new AccountException(AccountFailure.Unauthorized, "Invalid email or password.");

        var session = new Session(userId, clock.GetUtcNow());
        var role = await store.StartSessionAsync(session, cancellationToken);
        return new LoginResult(tokenIssuer.Issue(session, role), session.ExpiresAt);
    }

    public Task Handle(Logout request, CancellationToken cancellationToken) =>
        store.RevokeSessionAsync(request.UserId, request.SessionId, clock.GetUtcNow(), cancellationToken);

    public Task Handle(ChangeStatus request, CancellationToken cancellationToken)
    {
        if (!Enum.GetNames<AccountStatus>().Contains(request.Status, StringComparer.OrdinalIgnoreCase))
        {
            throw new AccountException(AccountFailure.InvalidInput, "Status must be Active, Suspended or Deactivated.");
        }

        var status = Enum.Parse<AccountStatus>(request.Status, ignoreCase: true);
        return store.ChangeStatusAsync(request, status, clock.GetUtcNow(), cancellationToken);
    }
}
