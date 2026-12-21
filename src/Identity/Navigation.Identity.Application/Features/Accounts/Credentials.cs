namespace Navigation.Identity.Application;

public sealed class Credentials
{
    public required string Email { get; init; }

    public required string Password { get; init; }
}
