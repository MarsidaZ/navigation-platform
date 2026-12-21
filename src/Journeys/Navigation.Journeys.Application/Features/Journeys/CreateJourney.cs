using MediatR;

namespace Navigation.Journeys.Application;

public sealed record CreateJourney(Guid UserId, CreateJourneyInput Input, string CorrelationId) : IRequest<JourneyDto>;
