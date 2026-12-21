using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Application;

public interface IJourneyStore
{
    Task AddAsync(Journey journey, string correlationId, CancellationToken cancellationToken);

    Task<JourneyDto?> GetAsync(Guid userId, Guid journeyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<JourneyDto>> ListAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(DeleteJourney request, CancellationToken cancellationToken);

    Task<PageResult<JourneyDto>> SearchAsync(SearchJourneys request, CancellationToken cancellationToken);

    Task<PageResult<MonthlyDistance>> GetMonthlyDistancesAsync(
        MonthlyStatistics request, CancellationToken cancellationToken);
}
