using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Navigation.Identity.Application;

namespace Navigation.Identity.Api;

internal sealed class AccountExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        IResult response;
        if (exception is ValidationException validation)
        {
            response = Results.ValidationProblem(validation.Errors
                .GroupBy(error => error.PropertyName)
                .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray()));
        }
        else if (exception is AccountException account)
        {
            var status = account.Failure switch
            {
                AccountFailure.InvalidInput => 400,
                AccountFailure.Unauthorized => 401,
                AccountFailure.Forbidden => 403,
                AccountFailure.NotFound => 404,
                AccountFailure.DuplicateEmail => 409,
                _ => 500,
            };
            response = Results.Problem(statusCode: status, detail: account.Message);
        }
        else
        {
            return false;
        }

        await response.ExecuteAsync(httpContext);
        return true;
    }
}
