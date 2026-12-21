using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Navigation.Identity.Application;

namespace Navigation.Identity.Api;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true)]
public sealed class AuthController(ISender sender) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> RegisterAsync(Credentials input, CancellationToken cancellationToken)
    {
        var userId = await sender.Send(new Register(input), cancellationToken);
        return this.StatusCode(StatusCodes.Status201Created, new { userId });
    }

    [HttpPost("login")]
    public Task<LoginResult> LoginAsync(Credentials input, CancellationToken cancellationToken) =>
        sender.Send(new Login(input), cancellationToken);

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> LogoutAsync(CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(this.User.FindFirst("sub")!.Value);
        var sessionId = Guid.Parse(this.User.FindFirst("sid")!.Value);
        await sender.Send(new Logout(userId, sessionId), cancellationToken);
        return this.NoContent();
    }
}
