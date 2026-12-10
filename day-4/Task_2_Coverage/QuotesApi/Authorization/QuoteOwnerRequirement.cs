using Microsoft.AspNetCore.Authorization;
using QuotesApi.Repositories;

namespace QuotesApi.Authorization;

/// <summary>The caller must own the quote named by the "id" route value.</summary>
public sealed class QuoteOwnerRequirement : IAuthorizationRequirement;

/// <summary>
/// A claim cannot answer "is this your quote?": it needs the stored quote, so the repository is
/// injected. Scoped, like the repository. Not calling Succeed is what produces the 403.
/// </summary>
public sealed class QuoteOwnerHandler(IQuoteRepository quotes, ILogger<QuoteOwnerHandler> logger)
    : AuthorizationHandler<QuoteOwnerRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        QuoteOwnerRequirement requirement)
    {
        if (context.Resource is not HttpContext http
            || !int.TryParse(http.GetRouteValue("id")?.ToString(), out var quoteId))
        {
            return; // Used somewhere without a quote id: deny.
        }

        var quote = await quotes.GetByIdAsync(quoteId, http.RequestAborted);
        if (quote is null)
        {
            context.Succeed(requirement); // Nothing to protect: let the endpoint answer 404.
            return;
        }

        var caller = context.User.GetOwnerKey();
        if (caller is not null && string.Equals(quote.OwnerId, caller, StringComparison.Ordinal))
        {
            context.Succeed(requirement);
            return;
        }

        logger.LogWarning("Denied access to quote {QuoteId}: the caller is not its owner", quoteId);
    }
}
