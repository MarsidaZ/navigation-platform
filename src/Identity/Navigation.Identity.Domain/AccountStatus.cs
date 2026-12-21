namespace Navigation.Identity.Domain;

public enum AccountStatus
{
    /// <summary>May authenticate and receive shares.</summary>
    Active,

    /// <summary>Temporarily blocked by an administrator.</summary>
    Suspended,

    /// <summary>Disabled until explicitly reactivated.</summary>
    Deactivated,
}
