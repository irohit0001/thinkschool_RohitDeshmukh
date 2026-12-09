using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

/// <summary>
/// Turns invariant violations thrown by aggregates into ProblemDetails responses.
/// </summary>
public sealed class DomainExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<DomainExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not DomainException domainException)
        {
            return false;
        }

        var (status, title) = domainException.Code switch
        {
            DomainErrorCode.InvalidName
                or DomainErrorCode.InvalidOwner
                or DomainErrorCode.InvalidAuthor
                or DomainErrorCode.InvalidText
                =>(StatusCodes.Status400BadRequest, "Validation failed"),
            DomainErrorCode.DuplicateQuote
                or DomainErrorCode.CollectionFull
                or DomainErrorCode.ConcurrencyConflict
                => (StatusCodes.Status409Conflict, "Conflict"),
            DomainErrorCode.ItemNotFound
                or DomainErrorCode.CollectionNotFound
                or DomainErrorCode.QuoteNotFound
                => (StatusCodes.Status404NotFound, "Not found"),
            _ => (StatusCodes.Status400BadRequest, "Domain rule violated")
        };

        logger.LogWarning(
            "Domain rule {Code} rejected request {Path}: {Message}",
            domainException.Code,
            httpContext.Request.Path,
            domainException.Message);

        httpContext.Response.StatusCode = status;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = domainException.Message,
                Extensions = { ["code"] = domainException.Code.ToString() }
            }
        });
    }
}
