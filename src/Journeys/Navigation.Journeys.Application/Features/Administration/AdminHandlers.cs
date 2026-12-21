using FluentValidation;
using MediatR;

namespace Navigation.Journeys.Application;

public sealed class AdminHandlers(
    IJourneyStore store,
    SearchJourneysValidator searchValidator,
    MonthlyStatisticsValidator statisticsValidator) :
    IRequestHandler<SearchJourneys, PageResult<JourneyDto>>,
    IRequestHandler<MonthlyStatistics, PageResult<MonthlyDistance>>
{
    public async Task<PageResult<JourneyDto>> Handle(SearchJourneys request, CancellationToken cancellationToken)
    {
        await searchValidator.ValidateAndThrowAsync(request, cancellationToken);
        return await store.SearchAsync(request, cancellationToken);
    }

    public async Task<PageResult<MonthlyDistance>> Handle(MonthlyStatistics request, CancellationToken cancellationToken)
    {
        await statisticsValidator.ValidateAndThrowAsync(request, cancellationToken);
        return await store.GetMonthlyDistancesAsync(request, cancellationToken);
    }
}
