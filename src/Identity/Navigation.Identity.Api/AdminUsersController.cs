using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Navigation.Identity.Application;

namespace Navigation.Identity.Api;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("admin/users")]
public sealed class AdminUsersController(ISender sender) : ControllerBase
{
    /// <summary>Change the status of a non-administrator account.</summary>
    /// <remarks>Admin only. Send Active, Suspended or Deactivated. Blocking the account revokes its sessions. Repeating the current status has no effect.</remarks>
    /// <param name="id">Account to update.</param>
    /// <param name="input">New account status.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>An empty response after the status check.</returns>
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType(204)]
    [ProducesResponseType<ProblemDetails>(404)]
    [ProducesResponseType<ProblemDetails>(409)]
    public async Task<IActionResult> ChangeStatusAsync(Guid id, StatusRequest input, CancellationToken cancellationToken)
    {
        var actorId = Guid.Parse(this.User.FindFirst("sub")!.Value);
        var correlationId = this.HttpContext.TraceIdentifier;
        await sender.Send(new ChangeStatus(id, actorId, input.Status, correlationId), cancellationToken);
        return this.NoContent();
    }

    public sealed record StatusRequest(string Status);
}
