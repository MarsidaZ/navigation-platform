using MediatR;

namespace Navigation.Identity.Application;

public sealed record ChangeStatus(Guid UserId, Guid ActorId, string Status, string CorrelationId) : IRequest;
