using MediatR;

namespace Navigation.Identity.Application;

public sealed record Logout(Guid UserId, Guid SessionId) : IRequest;
