using System.Globalization;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Navigation.Journeys.Application;

namespace Navigation.Journeys.Api;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("admin")]
public sealed class AdminJourneysController(ISender sender) : ControllerBase
{
    /// <summary>Filter and sort active journeys for all users.</summary>
    /// <remarks>Admin only. Dates are inclusive UTC days. Page starts at 1. PageSize is 1 to 100 (default 20). OrderBy supports Id, UserId, StartTime, ArrivalTime, TransportationType, DistanceKm and CreatedAt. Default is ArrivalTime Desc. Direction accepts Asc or Desc.</remarks>
    /// <param name="query">Filters and ordering for this page.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>The requested page of matching journeys.</returns>
    [HttpGet("journeys")]
    [ProducesResponseType<JourneyDto[]>(200)]
    public async Task<IActionResult> SearchAsync([FromQuery] SearchJourneys query, CancellationToken cancellationToken)
    {
        var result = await sender.Send(query, cancellationToken);
        this.Response.Headers["X-Total-Count"] = result.TotalCount.ToString(CultureInfo.InvariantCulture);
        return this.Ok(result.Items);
    }

    /// <summary>Get total distance per user for a UTC arrival month.</summary>
    /// <remarks>Admin only. Supply Year and Month (1 to 12). Page starts at 1. PageSize is 1 to 100 (default 20). Sort by UserId or TotalDistanceKm with Asc or Desc. Default is TotalDistanceKm Desc. Users with no matching journeys are omitted.</remarks>
    /// <param name="query">UTC month and paging options.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>One page of user totals.</returns>
    [HttpGet("statistics/monthly")]
    [ProducesResponseType<MonthlyDistance[]>(200)]
    public async Task<IActionResult> GetMonthlyDistancesAsync(
        [FromQuery] MonthlyStatistics query, CancellationToken cancellationToken)
    {
        var result = await sender.Send(query, cancellationToken);
        this.Response.Headers["X-Total-Count"] = result.TotalCount.ToString(CultureInfo.InvariantCulture);
        return this.Ok(result.Items);
    }
}
