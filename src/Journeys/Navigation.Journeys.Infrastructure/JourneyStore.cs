using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Navigation.Contracts;
using Navigation.Journeys.Application;
using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Infrastructure;

public sealed class JourneyStore(JourneyDatabase database, TimeProvider clock) : IJourneyStore
{
    internal static readonly Expression<Func<Journey, JourneyDto>> ToJourneyDto = journey => new JourneyDto(
        journey.Id,
        journey.UserId,
        journey.StartLocation,
        journey.StartTime,
        journey.ArrivalLocation,
        journey.ArrivalTime,
        journey.TransportationType,
        journey.DistanceKm,
        journey.IsDailyGoalAchieved,
        journey.CreatedAt);

    public async Task AddAsync(Journey journey, string correlationId, CancellationToken cancellationToken)
    {
        var payload = new JourneyCreated(journey.Id, journey.UserId, journey.CalendarDate, journey.DistanceKm);
        database.Journeys.Add(journey);
        database.OutboxMessages.Add(OutboxMessage.From(new EventEnvelope<JourneyCreated>(
            Guid.NewGuid(), nameof(JourneyCreated), 1, journey.CreatedAt, correlationId, payload)));
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<JourneyDto?> GetAsync(Guid userId, Guid journeyId, CancellationToken cancellationToken) =>
        database.Journeys.AsNoTracking()
            .Where(journey => journey.Id == journeyId && (journey.UserId == userId ||
                database.JourneyShares.Any(share => share.JourneyId == journey.Id && share.RecipientUserId == userId)))
            .Select(ToJourneyDto)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<JourneyDto>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        await database.Journeys.AsNoTracking()
            .Where(journey => journey.UserId == userId)
            .OrderByDescending(journey => journey.ArrivalTime)
            .ThenBy(journey => journey.Id)
            .Select(ToJourneyDto)
            .ToListAsync(cancellationToken);

    public async Task<bool> DeleteAsync(DeleteJourney request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var journey = await database.LockOwnedJourneyAsync(request.UserId, request.JourneyId, cancellationToken);
        if (journey is null || !journey.TryDelete(request.UserId, clock.GetUtcNow()))
        {
            return false;
        }

        await SharingStore.RevokeAllAccessAsync(database, journey, journey.DeletedAt!.Value, cancellationToken);
        var payload = new JourneyDeleted(journey.Id, journey.UserId, journey.CalendarDate, journey.DistanceKm);
        database.OutboxMessages.Add(OutboxMessage.From(new EventEnvelope<JourneyDeleted>(
            Guid.NewGuid(), nameof(JourneyDeleted), 1, journey.DeletedAt!.Value, request.CorrelationId, payload)));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<PageResult<JourneyDto>> SearchAsync(SearchJourneys request, CancellationToken cancellationToken)
    {
        var query = this.FilterJourneys(request);
        var totalCount = await query.CountAsync(cancellationToken);
        var descending = request.Direction.Equals("Desc", StringComparison.OrdinalIgnoreCase);
        IOrderedQueryable<Journey> Sort<T>(Expression<Func<Journey, T>> key) =>
            descending ? query.OrderByDescending(key) : query.OrderBy(key);

        var ordered = request.OrderBy.ToUpperInvariant() switch
        {
            "ID" => Sort(journey => journey.Id),
            "USERID" => Sort(journey => journey.UserId),
            "STARTTIME" => Sort(journey => journey.StartTime),
            "TRANSPORTATIONTYPE" => Sort(journey => journey.TransportationType),
            "DISTANCEKM" => Sort(journey => journey.DistanceKm),
            "CREATEDAT" => Sort(journey => journey.CreatedAt),
            _ => Sort(journey => journey.ArrivalTime),
        };
        var items = await ordered
            .ThenBy(journey => journey.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(ToJourneyDto)
            .ToListAsync(cancellationToken);
        return new PageResult<JourneyDto>(items, totalCount);
    }

    public async Task<PageResult<MonthlyDistance>> GetMonthlyDistancesAsync(
        MonthlyStatistics request, CancellationToken cancellationToken)
    {
        var monthStart = UtcMidnight(new DateOnly(request.Year, request.Month, 1));
        var query = database.Journeys.AsNoTracking().Where(journey => journey.ArrivalTime >= monthStart);
        if (request.Year < 9999 || request.Month < 12)
        {
            var nextMonthStart = monthStart.AddMonths(1);
            query = query.Where(journey => journey.ArrivalTime < nextMonthStart);
        }

        var totals = query.GroupBy(journey => journey.UserId)
            .Select(group => new { UserId = group.Key, DistanceKm = group.Sum(journey => journey.DistanceKm) });
        var totalCount = await totals.CountAsync(cancellationToken);
        var descending = request.Direction.Equals("Desc", StringComparison.OrdinalIgnoreCase);
        var ordered = (request.OrderBy.ToUpperInvariant(), descending) switch
        {
            ("USERID", true) => totals.OrderByDescending(total => total.UserId),
            ("USERID", false) => totals.OrderBy(total => total.UserId),
            (_, true) => totals.OrderByDescending(total => total.DistanceKm).ThenBy(total => total.UserId),
            _ => totals.OrderBy(total => total.DistanceKm).ThenBy(total => total.UserId),
        };
        var items = await ordered
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(total => new MonthlyDistance(total.UserId, total.DistanceKm))
            .ToListAsync(cancellationToken);
        return new PageResult<MonthlyDistance>(items, totalCount);
    }

    private static DateTimeOffset UtcMidnight(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

    private IQueryable<Journey> FilterJourneys(SearchJourneys filters)
    {
        var query = database.Journeys.AsNoTracking();
        if (filters.UserId is Guid userId)
        {
            query = query.Where(journey => journey.UserId == userId);
        }

        if (filters.TransportationType is string transportName)
        {
            var transportType = Enum.Parse<TransportationType>(transportName, ignoreCase: true);
            query = query.Where(journey => journey.TransportationType == transportType);
        }

        if (filters.StartFrom is DateOnly startFrom)
        {
            query = query.Where(journey => journey.StartTime >= UtcMidnight(startFrom));
        }

        if (filters.StartTo is DateOnly startTo && startTo < DateOnly.MaxValue)
        {
            query = query.Where(journey => journey.StartTime < UtcMidnight(startTo.AddDays(1)));
        }

        if (filters.ArrivalFrom is DateOnly arrivalFrom)
        {
            query = query.Where(journey => journey.ArrivalTime >= UtcMidnight(arrivalFrom));
        }

        if (filters.ArrivalTo is DateOnly arrivalTo && arrivalTo < DateOnly.MaxValue)
        {
            query = query.Where(journey => journey.ArrivalTime < UtcMidnight(arrivalTo.AddDays(1)));
        }

        return query;
    }
}
