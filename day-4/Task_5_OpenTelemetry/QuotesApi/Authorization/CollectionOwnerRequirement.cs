using Microsoft.AspNetCore.Authorization;
using QuotesApi.Repositories;

namespace QuotesApi.Authorization;

/// <summary>The caller must own the collection named by the "id" route value.</summary>
public sealed class CollectionOwnerRequirement : IAuthorizationRequirement;

/// <summary>Same idea as <see cref="QuoteOwnerHandler"/>, for collections.</summary>
public sealed class CollectionOwnerHandler(ICollectionRepository collections, ILogger<CollectionOwnerHandler> logger)
    : AuthorizationHandler<CollectionOwnerRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        CollectionOwnerRequirement requirement)
    {
        if (context.Resource is not HttpContext http
            || !Guid.TryParse(http.GetRouteValue("id")?.ToString(), out var collectionId))
        {
            return; // Used somewhere without a collection id: deny.
        }

        var collection = await collections.GetByIdAsync(collectionId, http.RequestAborted);
        if (collection is null)
        {
            context.Succeed(requirement); // Nothing to protect: let the endpoint answer 404.
            return;
        }

        var caller = context.User.GetOwnerKey();
        if (caller is not null && string.Equals(collection.OwnerId, caller, StringComparison.Ordinal))
        {
            context.Succeed(requirement);
            return;
        }

        logger.LogWarning("Denied access to collection {CollectionId}: the caller is not its owner", collectionId);
    }
}
