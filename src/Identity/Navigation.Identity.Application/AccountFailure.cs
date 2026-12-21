namespace Navigation.Identity.Application;

public enum AccountFailure
{
    /// <summary>A field or password policy failed validation.</summary>
    InvalidInput,

    /// <summary>The normalized email already belongs to an account.</summary>
    DuplicateEmail,

    /// <summary>Credentials could not be verified.</summary>
    Unauthorized,

    /// <summary>The account or target is restricted.</summary>
    Forbidden,

    /// <summary>The requested account does not exist.</summary>
    NotFound,
}
