using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using QuotesApi.Authorization;
using QuotesApi.Domain.Collections;
using QuotesApi.Repositories;

namespace QuotesApi.Tests.Unit.Authorization;

public class CollectionOwnerHandlerTests
{
    [Fact]
    public async Task HandleAsync_CallerOwnsTheCollection_Succeeds()
    {
        // Arrange
        var collection = Collection.Create("Favourites", "entra|abc");
        var collections = Substitute.For<ICollectionRepository>();
        collections.GetByIdAsync(collection.Id, Arg.Any<CancellationToken>()).Returns(collection);
        var handler = new CollectionOwnerHandler(collections, NullLogger<CollectionOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = collection.Id.ToString();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("oid", "abc")], "entra"));
        var context = new AuthorizationHandlerContext([new CollectionOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_CallerIsNotTheOwner_DoesNotSucceed()
    {
        // Arrange
        var collection = Collection.Create("Favourites", "entra|abc");
        var collections = Substitute.For<ICollectionRepository>();
        collections.GetByIdAsync(collection.Id, Arg.Any<CancellationToken>()).Returns(collection);
        var handler = new CollectionOwnerHandler(collections, NullLogger<CollectionOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = collection.Id.ToString();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("oid", "someone-else")], "entra"));
        var context = new AuthorizationHandlerContext([new CollectionOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_CollectionDoesNotExist_SucceedsSoTheEndpointCanAnswerNotFound()
    {
        // Arrange
        var handler = new CollectionOwnerHandler(Substitute.For<ICollectionRepository>(), NullLogger<CollectionOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = Guid.NewGuid().ToString();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));
        var context = new AuthorizationHandlerContext([new CollectionOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("5")]
    public async Task HandleAsync_RouteIdIsNotAGuid_DoesNotSucceedAndDoesNotQueryTheRepository(string routeId)
    {
        // Arrange
        var collections = Substitute.For<ICollectionRepository>();
        var handler = new CollectionOwnerHandler(collections, NullLogger<CollectionOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = routeId;
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));
        var context = new AuthorizationHandlerContext([new CollectionOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await collections.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }
}
