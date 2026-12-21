using MediatR;

namespace Navigation.Journeys.Application;

public sealed class SearchJourneys : IRequest<PageResult<JourneyDto>>
{
    public Guid? UserId { get; init; }

    public string? TransportationType { get; init; }

    public DateOnly? StartFrom { get; init; }

    public DateOnly? StartTo { get; init; }

    public DateOnly? ArrivalFrom { get; init; }

    public DateOnly? ArrivalTo { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 20;

    public string OrderBy { get; init; } = "ArrivalTime";

    public string Direction { get; init; } = "Desc";
}
