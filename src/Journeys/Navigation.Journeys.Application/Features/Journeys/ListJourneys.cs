using MediatR;

namespace Navigation.Journeys.Application;

public sealed record ListJourneys(Guid UserId) : IRequest<IReadOnlyList<JourneyDto>>;
