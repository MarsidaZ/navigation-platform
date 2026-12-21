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
    UserManager<ApplicationUser> users) : IIdentityStore
{
    public async Task<Guid> RegisterAsync(string email, string password, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = new ApplicationUser { UserName = email, Email = email };
        try
        {
            var result = await users.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
                {
                    throw DuplicateEmail();
                }

                var messages = result.Errors.Where(error => error.Code.StartsWith("Password", StringComparison.Ordinal))
                    .Select(error => error.Description);
                throw new AccountException(AccountFailure.InvalidInput, string.Join(" ", messages.DefaultIfEmpty("Invalid email.")));
            }

            if (!(await users.AddToRoleAsync(user, "User")).Succeeded)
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
        var user = await users.FindByEmailAsync(email);
        if (user is null || !await users.CheckPasswordAsync(user, password))
        {
            return null;
        }

        return user.Id;
    }

    public async Task<string> StartSessionAsync(Session session, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // Refresh the status under the same lock used by an administrator blocking the account.
        var user = await this.LockUser(session.UserId).AsNoTracking().SingleAsync(cancellationToken);
        if (user.Status != AccountStatus.Active)
        {
            throw new AccountException(AccountFailure.Forbidden, $"Account is {user.Status}.");
        }

        var role = await users.IsInRoleAsync(user, "Admin") ? "Admin" : "User";
        database.Sessions.Add(session);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return role;
    }

    public async Task RevokeAsync(Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var session = await database.Sessions.SingleAsync(
            item => item.UserId == userId && item.Id == sessionId, cancellationToken);
        session.Revoke(now);
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> IsActiveAsync(Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var session = await (
            from item in database.Sessions.AsNoTracking()
            join user in database.Users on item.UserId equals user.Id
            where item.Id == sessionId && user.Id == userId && user.Status == AccountStatus.Active
            select item).SingleOrDefaultAsync(cancellationToken);

        return session?.IsValidAt(now) == true;
    }

    public async Task<bool> AllActiveAsync(Guid[] userIds, CancellationToken cancellationToken) =>
        await database.Users.CountAsync(user => userIds.Contains(user.Id) && user.Status == AccountStatus.Active, cancellationToken)
            == userIds.Distinct().Count();

    public async Task ChangeStatusAsync(
        ChangeStatus command,
        AccountStatus status,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var user = await this.LockUser(command.UserId).SingleOrDefaultAsync(cancellationToken)
            ?? throw new AccountException(AccountFailure.NotFound, "User not found.");

        if (await users.IsInRoleAsync(user, "Admin"))
        {
            throw new AccountException(AccountFailure.Forbidden, "Administrator accounts cannot be modified.");
        }

        var audit = UserStatusAudit.ForChange(user.Id, command.ActorId, user.Status, status, now);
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
        database.OutboxMessages.Add(CreateMessage(audit, command.CorrelationId));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static AccountException DuplicateEmail() =>
        new(AccountFailure.DuplicateEmail, "Email is already registered.");

    private static OutboxMessage CreateMessage(UserStatusAudit audit, string correlationId)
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

    private IQueryable<ApplicationUser> LockUser(Guid id) =>
        database.Users.FromSql($"SELECT * FROM \"AspNetUsers\" WHERE \"Id\" = {id} FOR UPDATE");
}
