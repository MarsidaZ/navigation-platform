using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Navigation.Journeys.Application;

namespace Navigation.Journeys.Api;

[ApiController]
[Authorize]
[Route("api/journeys")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SharingController(ISender sender, PublicLinkAddress address) : ControllerBase
{
    private Guid CurrentUserId => Guid.Parse(this.User.FindFirst("sub")!.Value);

    /// <summary>Grant read access to active users.</summary>
    /// <remarks>Owner only. Send a nonempty JSON array of recipient GUIDs. Duplicates are ignored. Unknown users, inactive users and the owner invalidate the entire batch.</remarks>
    /// <param name="id">Saved journey ID.</param>
    /// <param name="recipientIds">Active user IDs to grant access.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>An empty response after checking all recipients.</returns>
    [HttpPost("{id:guid}/share")]
    [ProducesResponseType(204)]
    [ProducesResponseType<ProblemDetails>(404)]
    public async Task<IActionResult> ShareAsync(Guid id, [FromBody] Guid[] recipientIds, CancellationToken cancellationToken)
    {
        var found = await sender.Send(new ShareJourney(this.CurrentUserId, id, recipientIds), cancellationToken);
        return found ? this.NoContent() : this.NotFound();
    }

    /// <summary>Remove a recipient’s read access.</summary>
    /// <remarks>Owner only. Repeated revocation returns 204.</remarks>
    /// <param name="id">Saved journey ID.</param>
    /// <param name="userId">Recipient whose access should be removed.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>An empty response after removing the permission.</returns>
    [HttpDelete("{id:guid}/share/{userId:guid}")]
    [ProducesResponseType(204)]
    [ProducesResponseType<ProblemDetails>(404)]
    public async Task<IActionResult> UnshareAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var found = await sender.Send(new UnshareJourney(this.CurrentUserId, id, userId), cancellationToken);
        return found ? this.NoContent() : this.NotFound();
    }

    /// <summary>List active journeys shared directly with you.</summary>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>Journeys shared with the caller.</returns>
    [HttpGet("shared")]
    [ProducesResponseType<JourneyDto[]>(200)]
    public Task<IReadOnlyList<JourneyDto>> ListSharedAsync(CancellationToken cancellationToken) =>
        sender.Send(new ListSharedJourneys(this.CurrentUserId), cancellationToken);

    /// <summary>Create a public URL and revoke the previous one.</summary>
    /// <remarks>Owner only. Store this secret URL securely. It is returned only once and stays valid until replacement, revocation or deletion.</remarks>
    /// <param name="id">Saved journey ID.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>The new public URL.</returns>
    [HttpPost("{id:guid}/public-link")]
    [ProducesResponseType<PublicLinkResponse>(201)]
    [ProducesResponseType<ProblemDetails>(404)]
    public async Task<IActionResult> CreateLinkAsync(Guid id, CancellationToken cancellationToken)
    {
        var token = await sender.Send(new CreatePublicLink(this.CurrentUserId, id), cancellationToken);
        return token is null
            ? this.NotFound()
            : this.StatusCode(StatusCodes.Status201Created, new PublicLinkResponse(address.ForToken(token)));
    }

    /// <summary>Revoke the active public link for your journey.</summary>
    /// <param name="id">Saved journey ID.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>An empty response after revocation.</returns>
    [HttpDelete("{id:guid}/public-link")]
    [ProducesResponseType(204)]
    [ProducesResponseType<ProblemDetails>(404)]
    public async Task<IActionResult> RevokeLinkAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await sender.Send(new RevokePublicLink(this.CurrentUserId, id), cancellationToken);
        return found ? this.NoContent() : this.NotFound();
    }

    /// <summary>Read a journey using a public token.</summary>
    /// <remarks>No sign-in required. Only locations, times, transport and distance are returned. Unknown tokens return 404. Revoked links and deleted journeys return 410.</remarks>
    /// <param name="token">Secret token from the public URL.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>Public journey details without account identifiers.</returns>
    [AllowAnonymous]
    [ProducesResponseType<PublicJourneyDto>(200)]
    [ProducesResponseType<ProblemDetails>(404)]
    [ProducesResponseType<ProblemDetails>(410)]
    [HttpGet("/api/public/journeys/{token}")]
    public async Task<IActionResult> GetPublicJourneyAsync(string token, CancellationToken cancellationToken)
    {
        this.Response.Headers["Referrer-Policy"] = "no-referrer";
        var result = await sender.Send(GetPublicJourney.FromToken(token), cancellationToken);
        return result switch
        {
            null => this.NotFound(),
            { Journey: null } => this.StatusCode(StatusCodes.Status410Gone),
            _ => this.Ok(result.Journey),
        };
    }

    public sealed record PublicLinkResponse(Uri Url);
}
