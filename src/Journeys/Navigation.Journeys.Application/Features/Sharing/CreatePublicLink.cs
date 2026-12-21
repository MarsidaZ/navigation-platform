using MediatR;

namespace Navigation.Journeys.Application;

public sealed record CreatePublicLink(Guid UserId, Guid JourneyId) : IRequest<string?>;
