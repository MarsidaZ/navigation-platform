using MediatR;

namespace Navigation.Journeys.Application;

public sealed record ShareJourney(Guid UserId, Guid JourneyId, Guid[] RecipientIds) : IRequest<bool>;
