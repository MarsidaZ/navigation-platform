using Microsoft.AspNetCore.Mvc;
using Navigation.Contracts;
using Navigation.Identity.Application;

namespace Navigation.Identity.Api;

[ApiController]
[ServiceFilter<ServiceKeyFilter>]
[Route("internal")]
[ResponseCache(NoStore = true)]
public sealed class InternalController(IIdentityStore store, TimeProvider clock) : ControllerBase
{
    [HttpPost("sessions/validate")]
    public async Task<IActionResult> ValidateSessionAsync(SessionCheck input, CancellationToken cancellationToken)
    {
        var valid = await store.IsActiveAsync(input.UserId, input.SessionId, clock.GetUtcNow(), cancellationToken);
        return this.Ok(new { valid });
    }

    [HttpPost("users/validate")]
    public async Task<IActionResult> ValidateUsersAsync(RecipientCheck input, CancellationToken cancellationToken)
    {
        if (input.UserIds.Length == 0)
        {
            return this.BadRequest();
        }

        var valid = await store.AllActiveAsync(input.UserIds, cancellationToken);
        return this.Ok(new { valid });
    }
}
