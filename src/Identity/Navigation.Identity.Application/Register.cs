using MediatR;

namespace Navigation.Identity.Application;

public sealed record Register(Credentials Credentials) : IRequest<Guid>;
