using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Navigation.Journeys.Application;

namespace Navigation.Journeys.Api;

[ApiController]
[Authorize]
[Route("api/journeys")]
public sealed class JourneysController(ISender sender) : ControllerBase
{
    private Guid CurrentUserId => Guid.Parse(this.User.FindFirst("sub")!.Value);

    private string CorrelationId => this.HttpContext.TraceIdentifier;

    /// <summary>Save a completed journey.</summary>
    /// <remarks>Include UTC offsets. Arrival must follow departure and cannot be in the future. Distance is positive with up to two decimals. Use Walking, Bicycle, Car, Bus, Train, Airplane or Other. The reward marker updates asynchronously.</remarks>
    /// <param name="input">Travel details and distance in kilometers.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>The saved journey and its location.</returns>
    [HttpPost]
    [ProducesResponseType<JourneyDto>(201)]
    public async Task<IActionResult> CreateAsync(CreateJourneyInput input, CancellationToken cancellationToken)
    {
        var command = new CreateJourney(this.CurrentUserId, input, this.CorrelationId);
        var journey = await sender.Send(command, cancellationToken);
        return this.Created($"/api/journeys/{journey.Id}", journey);
    }

    /// <summary>List your active journeys by latest arrival.</summary>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>The caller's active journeys.</returns>
    [HttpGet]
    [ProducesResponseType<JourneyDto[]>(200)]
    public Task<IReadOnlyList<JourneyDto>> ListAsync(CancellationToken cancellationToken) =>
        sender.Send(new ListJourneys(this.CurrentUserId), cancellationToken);

    /// <summary>Read a journey you own or that was shared with you.</summary>
    /// <remarks>Missing, deleted and inaccessible journeys return 404.</remarks>
    /// <param name="id">Saved journey ID.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>The requested journey.</returns>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<JourneyDto>(200)]
    [ProducesResponseType<ProblemDetails>(404)]
    public async Task<IActionResult> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var journey = await sender.Send(new GetJourney(this.CurrentUserId, id), cancellationToken);
        return journey is null ? this.NotFound() : this.Ok(journey);
    }

    /// <summary>Delete your journey and revoke all access.</summary>
    /// <remarks>An earned badge is retained. The worker reduces the daily total asynchronously.</remarks>
    /// <param name="id">Saved journey ID.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>An empty response after the soft deletion.</returns>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(204)]
    [ProducesResponseType<ProblemDetails>(404)]
    [ProducesResponseType<ProblemDetails>(409)]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteJourney(this.CurrentUserId, id, this.CorrelationId);
        var deleted = await sender.Send(command, cancellationToken);
        return deleted ? this.NoContent() : this.NotFound();
    }
}
