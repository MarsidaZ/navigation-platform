using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Navigation.Contracts;
using Navigation.Identity.Application;
using Navigation.Identity.Domain;
using Npgsql;

namespace Navigation.Identity.Infrastructure;

internal sealed class IdentityStore(
    IdentityDatabase database,
    UserManager<ApplicationUser> userManager) : IIdentityStore
{
    public async Task<Guid> RegisterAsync(string email, string password, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = new ApplicationUser { UserName = email, Email = email };
        try
        {
            var createResult = await userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                throw RegistrationError(createResult);
            }

            var roleResult = await userManager.AddToRoleAsync(user, "User");
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException("User role assignment failed.");
            }

            await transaction.CommitAsync(cancellationToken);
            return user.Id;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "EmailIndex" or "UserNameIndex" })
        {
            throw DuplicateEmail();
        }
    }

    public async Task<Guid?> VerifyCredentialsAsync(string email, string password)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null || !await userManager.CheckPasswordAsync(user, password))
        {
            return null;
        }

        return user.Id;
    }

    public async Task<string> StartSessionAsync(Session session, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // Refresh the status under the same lock used by an administrator blocking the account.
        var user = await this.UserForUpdate(session.UserId).AsNoTracking().SingleAsync(cancellationToken);
        if (user.Status != AccountStatus.Active)
        {
            throw new AccountException(AccountFailure.Forbidden, $"Account is {user.Status}.");
        }

        var role = await userManager.IsInRoleAsync(user, "Admin") ? "Admin" : "User";
        database.Sessions.Add(session);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return role;
    }

    public async Task RevokeSessionAsync(
        Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sessionToRevoke = await database.Sessions.SingleAsync(
            session => session.UserId == userId && session.Id == sessionId, cancellationToken);
        sessionToRevoke.Revoke(now);
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> IsSessionActiveAsync(
        Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var matchingSession = await (
            from session in database.Sessions.AsNoTracking()
            join user in database.Users on session.UserId equals user.Id
            where session.Id == sessionId && user.Id == userId && user.Status == AccountStatus.Active
            select session).SingleOrDefaultAsync(cancellationToken);

        return matchingSession?.IsValidAt(now) == true;
    }

    public async Task<bool> AreAllUsersActiveAsync(Guid[] userIds, CancellationToken cancellationToken) =>
        await database.Users.CountAsync(user => userIds.Contains(user.Id) && user.Status == AccountStatus.Active, cancellationToken)
            == userIds.Distinct().Count();

    public async Task ChangeStatusAsync(
        ChangeStatus command,
        AccountStatus status,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = await this.UserForUpdate(command.UserId).SingleOrDefaultAsync(cancellationToken)
            ?? throw new AccountException(AccountFailure.NotFound, "User not found.");

        if (await userManager.IsInRoleAsync(user, "Admin"))
        {
            throw new AccountException(AccountFailure.Forbidden, "Administrator accounts cannot be modified.");
        }

        var audit = UserStatusAudit.CreateIfChanged(user.Id, command.ActorId, user.Status, status, now);
        if (audit is null)
        {
            return;
        }

        user.Status = status;
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        if (audit.RevokesSessions)
        {
            await database.Sessions.Where(session => session.UserId == user.Id && session.RevokedAt == null)
                .ExecuteUpdateAsync(update => update.SetProperty(session => session.RevokedAt, now), cancellationToken);
        }

        database.UserStatusAudits.Add(audit);
        database.OutboxMessages.Add(CreateStatusChangedMessage(audit, command.CorrelationId));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static AccountException RegistrationError(IdentityResult result)
    {
        if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
        {
            return DuplicateEmail();
        }

        var passwordErrors = result.Errors
            .Where(error => error.Code.StartsWith("Password", StringComparison.Ordinal))
            .Select(error => error.Description);
        return new AccountException(
            AccountFailure.InvalidInput,
            string.Join(" ", passwordErrors.DefaultIfEmpty("Invalid email.")));
    }

    private static AccountException DuplicateEmail() =>
        new(AccountFailure.DuplicateEmail, "Email is already registered.");

    private static OutboxMessage CreateStatusChangedMessage(UserStatusAudit audit, string correlationId)
    {
        var payload = new UserStatusChanged(
            audit.UserId, audit.PreviousStatus.ToString(), audit.NewStatus.ToString(), audit.Timestamp);
        var envelope = new EventEnvelope<UserStatusChanged>(
            Guid.NewGuid(), nameof(UserStatusChanged), 1, audit.Timestamp, correlationId, payload);

        return new OutboxMessage
        {
            EventId = envelope.EventId,
            Type = envelope.Type,
            Payload = JsonSerializer.Serialize(envelope),
            CorrelationId = correlationId,
            OccurredAt = audit.Timestamp,
        };
    }

    private IQueryable<ApplicationUser> UserForUpdate(Guid userId) =>
        database.Users.FromSql($"SELECT * FROM \"AspNetUsers\" WHERE \"Id\" = {userId} FOR UPDATE");
}
