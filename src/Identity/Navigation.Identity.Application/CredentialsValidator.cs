using FluentValidation;

namespace Navigation.Identity.Application;

public sealed class CredentialsValidator : AbstractValidator<Credentials>
{
    public CredentialsValidator()
    {
        this.RuleFor(input => input.Email).NotEmpty().MaximumLength(256).EmailAddress();
        this.RuleFor(input => input.Password).NotEmpty().MaximumLength(256);
    }
}
