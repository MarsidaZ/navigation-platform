namespace Navigation.Journeys.Api;

public sealed class PublicLinkAddress
{
    private readonly Uri baseUri;

    public PublicLinkAddress(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
        {
            throw new InvalidOperationException("PublicLinks:BaseUrl must use HTTPS or local loopback HTTP.");
        }

        this.baseUri = new Uri(uri.AbsoluteUri.TrimEnd('/') + "/api/public/journeys/");
    }

    public Uri ForToken(string token) => new(this.baseUri, token);
}
