using MediatR;

namespace Navigation.Journeys.Application;

public sealed record UnshareJourney(Guid UserId, Guid JourneyId, Guid RecipientId) : IRequest<bool>;
