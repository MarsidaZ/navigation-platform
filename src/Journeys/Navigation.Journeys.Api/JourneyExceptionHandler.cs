using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Navigation.Journeys.Application;
using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Api;

internal sealed class JourneyExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        IResult? response = exception switch
        {
            InvalidJourneyException error => Results.Problem(statusCode: 400, detail: error.Message),
            IdentityUnavailableException error => Results.Problem(statusCode: 503, detail: error.Message),
            DbUpdateConcurrencyException => Results.Problem(statusCode: 409, detail: "The journey changed during this request."),
            ValidationException validation => Results.ValidationProblem(validation.Errors
                .GroupBy(error => error.PropertyName)
                .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray())),
            _ => null,
        };
        if (response is null)
        {
            return false;
        }

        await response.ExecuteAsync(httpContext);
        return true;
    }
}
