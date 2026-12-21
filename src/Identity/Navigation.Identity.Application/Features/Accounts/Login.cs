using MediatR;

namespace Navigation.Identity.Application;

public sealed record Login(Credentials Credentials) : IRequest<LoginResult>;
