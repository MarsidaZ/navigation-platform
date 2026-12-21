namespace Navigation.Contracts;

public sealed record UserStatusChanged(
    Guid UserId,
    string PreviousStatus,
    string NewStatus,
    DateTimeOffset Timestamp);
