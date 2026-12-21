using MediatR;

namespace Navigation.Journeys.Application;

public sealed class MonthlyStatistics : IRequest<PageResult<MonthlyDistance>>
{
    public int Year { get; init; }

    public int Month { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 20;

    public string OrderBy { get; init; } = "TotalDistanceKm";

    public string Direction { get; init; } = "Desc";
}
