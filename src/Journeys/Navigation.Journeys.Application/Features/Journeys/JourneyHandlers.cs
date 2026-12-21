using MediatR;
using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Application;

public sealed class JourneyHandlers(IJourneyStore store, TimeProvider clock) :
    IRequestHandler<CreateJourney, JourneyDto>,
    IRequestHandler<GetJourney, JourneyDto?>,
    IRequestHandler<ListJourneys, IReadOnlyList<JourneyDto>>,
    IRequestHandler<DeleteJourney, bool>
{
    public async Task<JourneyDto> Handle(CreateJourney request, CancellationToken cancellationToken)
    {
        var input = request.Input;
        if (!Enum.GetNames<TransportationType>().Contains(input.TransportationType, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidJourneyException("Unknown transportation type.");
        }

        var journey = Journey.Create(
            request.UserId,
            input.StartLocation,
            input.StartTime,
            input.ArrivalLocation,
            input.ArrivalTime,
            Enum.Parse<TransportationType>(input.TransportationType, ignoreCase: true),
            input.DistanceKm,
            clock.GetUtcNow());

        await store.AddAsync(journey, request.CorrelationId, cancellationToken);
        return JourneyDto.From(journey);
    }

    public Task<JourneyDto?> Handle(GetJourney request, CancellationToken cancellationToken) =>
        store.GetAsync(request.UserId, request.JourneyId, cancellationToken);

    public Task<IReadOnlyList<JourneyDto>> Handle(ListJourneys request, CancellationToken cancellationToken) =>
        store.ListAsync(request.UserId, cancellationToken);

    public Task<bool> Handle(DeleteJourney request, CancellationToken cancellationToken) =>
        store.DeleteAsync(request, cancellationToken);
}
