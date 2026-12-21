using Navigation.Identity.Domain;

namespace Navigation.Identity.Application;

public interface ITokenIssuer
{
    string Issue(Session session, string role);
}
