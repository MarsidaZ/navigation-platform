namespace Navigation.Identity.Application;

public sealed class AccountException(AccountFailure failure, string message) : Exception(message)
{
    public AccountFailure Failure { get; } = failure;
}
