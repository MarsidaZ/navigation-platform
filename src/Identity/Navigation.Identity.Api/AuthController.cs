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
    /// <summary>Register an active account with the User role.</summary>
    /// <remarks>Provide a unique email and a password of 12 to 256 characters including upper and lower case, a digit and a symbol. Use the returned userId for direct sharing.</remarks>
    /// <param name="input">Email and password.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>The new user ID.</returns>
    [HttpPost("register")]
    [ProducesResponseType<RegisteredUser>(201)]
    [ProducesResponseType<ProblemDetails>(409)]
    public async Task<IActionResult> RegisterAsync(Credentials input, CancellationToken cancellationToken)
    {
        var userId = await sender.Send(new Register(input), cancellationToken);
        return this.StatusCode(StatusCodes.Status201Created, new RegisteredUser(userId));
    }

    /// <summary>Sign in and get a 15-minute bearer token.</summary>
    /// <remarks>Paste the accessToken value into Authorize. Five attempts per minute per IP are allowed. A blocked account receives 403 after valid credentials.</remarks>
    /// <param name="input">Email and password.</param>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>The JWT and its UTC expiration.</returns>
    [HttpPost("login")]
    [ProducesResponseType<LoginResult>(200)]
    [ProducesResponseType<ProblemDetails>(401)]
    [ProducesResponseType<ProblemDetails>(403)]
    [ProducesResponseType<ProblemDetails>(429)]
    public Task<LoginResult> LoginAsync(Credentials input, CancellationToken cancellationToken) =>
        sender.Send(new Login(input), cancellationToken);

    /// <summary>Revoke the current session and keep other sessions active.</summary>
    /// <param name="cancellationToken">Signals request cancellation.</param>
    /// <returns>An empty response after revocation.</returns>
    [Authorize]
    [HttpPost("logout")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> LogoutAsync(CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(this.User.FindFirst("sub")!.Value);
        var sessionId = Guid.Parse(this.User.FindFirst("sid")!.Value);
        await sender.Send(new Logout(userId, sessionId), cancellationToken);
        return this.NoContent();
    }

    public sealed record RegisteredUser(Guid UserId);
}
