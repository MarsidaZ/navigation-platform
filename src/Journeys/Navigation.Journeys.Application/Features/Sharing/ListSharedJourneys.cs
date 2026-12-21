using MediatR;

namespace Navigation.Journeys.Application;

public sealed record ListSharedJourneys(Guid UserId) : IRequest<IReadOnlyList<JourneyDto>>;
