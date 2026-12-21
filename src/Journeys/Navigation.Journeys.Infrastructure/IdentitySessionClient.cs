using System.Net.Http.Json;
using System.Text.Json;
using Navigation.Contracts;
using Navigation.Journeys.Application;

namespace Navigation.Journeys.Infrastructure;

public sealed class IdentitySessionClient(HttpClient client) : IRecipientValidator
{
    public Task<bool?> IsSessionActiveAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken) =>
        this.PostValidationAsync("internal/sessions/validate", new SessionCheck(userId, sessionId), cancellationToken);

    public Task<bool?> AreAllUsersActiveAsync(Guid[] userIds, CancellationToken cancellationToken) =>
        this.PostValidationAsync("internal/users/validate", new RecipientCheck(userIds), cancellationToken);

    private async Task<bool?> PostValidationAsync<T>(string path, T request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.PostAsJsonAsync(path, request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var reply = await response.Content.ReadFromJsonAsync<ValidationReply>(cancellationToken);
            return reply?.Valid;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException ||
            (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private sealed record ValidationReply(bool? Valid);
}
