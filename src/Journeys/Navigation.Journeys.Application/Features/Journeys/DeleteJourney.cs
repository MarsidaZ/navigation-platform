using MediatR;

namespace Navigation.Journeys.Application;

public sealed record DeleteJourney(Guid UserId, Guid JourneyId, string CorrelationId) : IRequest<bool>;
