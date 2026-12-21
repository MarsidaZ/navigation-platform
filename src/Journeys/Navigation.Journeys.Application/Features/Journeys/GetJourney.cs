using MediatR;

namespace Navigation.Journeys.Application;

public sealed record GetJourney(Guid UserId, Guid JourneyId) : IRequest<JourneyDto?>;
