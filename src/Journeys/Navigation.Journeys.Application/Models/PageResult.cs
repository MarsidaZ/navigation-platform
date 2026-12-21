namespace Navigation.Journeys.Application;

public sealed record PageResult<T>(IReadOnlyList<T> Items, int TotalCount);
