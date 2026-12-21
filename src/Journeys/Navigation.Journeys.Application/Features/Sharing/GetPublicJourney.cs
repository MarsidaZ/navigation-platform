using MediatR;
using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Application;

public sealed record GetPublicJourney(string TokenHash) : IRequest<PublicJourneyResult?>
{
    public static GetPublicJourney FromToken(string token) =>
        new(PublicLink.HashToken(token));
}
