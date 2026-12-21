namespace Navigation.Identity.Application;

public sealed record LoginResult(string AccessToken, DateTimeOffset ExpiresAt);
