using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using QuotesApi.Authorization;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests.Unit.Authorization;

public class QuoteOwnerHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_CallerOwnsTheQuote_Succeeds()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("Ada", "Text", Now, "local|1").Value);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_CallerIsNotTheOwner_DoesNotSucceed()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("Ada", "Text", Now, "local|1").Value);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "2")], "local"));
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_SameSubjectFromAnotherScheme_DoesNotSucceed()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("Ada", "Text", Now, "local|1").Value);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "entra"));
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_QuoteHasNoOwner_DoesNotSucceed()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("Ada", "Text", Now).Value);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_CallerHasNoSubject_DoesNotSucceed()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("Ada", "Text", Now, "local|1").Value);
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "5";
        var user = new ClaimsPrincipal(new ClaimsIdentity([], "local"));
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_QuoteDoesNotExist_SucceedsSoTheEndpointCanAnswer404()
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        http.Request.RouteValues["id"] = "999";
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData(null)]
    public async Task HandleAsync_RouteIdIsNotANumber_DoesNotSucceedAndDoesNotQueryTheRepository(string? routeId)
    {
        // Arrange
        var quotes = Substitute.For<IQuoteRepository>();
        var handler = new QuoteOwnerHandler(quotes, NullLogger<QuoteOwnerHandler>.Instance);
        var http = new DefaultHttpContext();
        if (routeId is not null) http.Request.RouteValues["id"] = routeId;
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, http);

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await quotes.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    [Fact]
    public async Task HandleAsync_ResourceIsNotAnHttpContext_DoesNotSucceed()
    {
        // Arrange
        var handler = new QuoteOwnerHandler(Substitute.For<IQuoteRepository>(), NullLogger<QuoteOwnerHandler>.Instance);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, resource: "not an http context");

        // Act
        await handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }
}
