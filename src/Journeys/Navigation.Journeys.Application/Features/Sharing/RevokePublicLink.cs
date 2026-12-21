using MediatR;

namespace Navigation.Journeys.Application;

public sealed record RevokePublicLink(Guid UserId, Guid JourneyId) : IRequest<bool>;
