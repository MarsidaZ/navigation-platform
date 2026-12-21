namespace Navigation.Journeys.Application;

public interface IRecipientValidator
{
    Task<bool?> AreAllUsersActiveAsync(Guid[] userIds, CancellationToken cancellationToken);
}
