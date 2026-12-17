using System.Diagnostics;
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
    [HttpPatch("{id:guid}/status")]
    public async Task<IActionResult> ChangeStatusAsync(Guid id, StatusRequest input, CancellationToken cancellationToken)
    {
        var actorId = Guid.Parse(this.User.FindFirst("sub")!.Value);
        var correlationId = Activity.Current?.TraceId.ToString() ?? this.HttpContext.TraceIdentifier;
        await sender.Send(new ChangeStatus(id, actorId, input.Status, correlationId), cancellationToken);
        return this.NoContent();
    }

    public sealed record StatusRequest(string Status);
}
