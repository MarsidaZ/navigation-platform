using Microsoft.AspNetCore.Identity;
using Navigation.Identity.Domain;

namespace Navigation.Identity.Infrastructure;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public AccountStatus Status { get; set; } = AccountStatus.Active;
}
