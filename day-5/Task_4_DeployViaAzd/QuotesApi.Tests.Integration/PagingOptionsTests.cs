using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Endpoints;
using QuotesApi.Infrastructure;

namespace QuotesApi.Tests.Integration;

/// <summary>
/// GET /api/quotes takes its page sizes from the "Paging" section through IOptionsSnapshot.
/// </summary>
public class PagingOptionsTests
{
    [Fact]
    public async Task PageSize_ComesFromConfiguration_DefaultWhenNotAsked_CappedAtTheMaximum()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        factory.Settings["Paging:DefaultPageSize"] = "3";
        factory.Settings["Paging:MaxPageSize"] = "4";
        using var client = await SeedQuotesAsync(factory, count: 6);

        // Act
        var notAsked = await CountAsync(client, "/api/quotes");
        var tooMany = await CountAsync(client, "/api/quotes?size=50");
        var withinLimit = await CountAsync(client, "/api/quotes?size=2");

        // Assert
        notAsked.Should().Be(3);
        tooMany.Should().Be(4);
        withinLimit.Should().Be(2);
    }

    [Fact]
    public async Task ChangedConfiguration_ReachesTheNextRequest_ThroughIOptionsSnapshot_ButNotIOptions()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        factory.Settings["Paging:DefaultPageSize"] = "3";
        using var client = await SeedQuotesAsync(factory, count: 6);
        var singleton = factory.Services.GetRequiredService<IOptions<PagingOptions>>();
        singleton.Value.DefaultPageSize.Should().Be(3);
        (await CountAsync(client, "/api/quotes")).Should().Be(3);

        // Act: what a reload of an edited appsettings.json does, without touching the file.
        factory.Services.GetRequiredService<IConfiguration>()["Paging:DefaultPageSize"] = "5";
        var afterChange = await CountAsync(client, "/api/quotes");

        // Assert
        afterChange.Should().Be(5, "IOptionsSnapshot binds again for every request (scope)");
        singleton.Value.DefaultPageSize.Should().Be(3, "IOptions binds once and keeps that value for the app's lifetime");
    }

    [Fact]
    public void InvalidPaging_StopsTheAppAtStartup()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        factory.Settings["Paging:DefaultPageSize"] = "50";
        factory.Settings["Paging:MaxPageSize"] = "10";

        // Act: the first use of the factory starts the host.
        var act = () => factory.CreateClient();

        // Assert
        act.Should().Throw<OptionsValidationException>().WithMessage("*DefaultPageSize*MaxPageSize*");
    }

    private static async Task<HttpClient> SeedQuotesAsync(QuotesApiFactory factory, int count)
    {
        var client = await factory.NewAuthenticatedClientAsync();
        for (var i = 1; i <= count; i++)
        {
            var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest($"Author {i}", $"Quote number {i}."));
            response.EnsureSuccessStatusCode();
        }
        return client;
    }

    private static async Task<int> CountAsync(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<JsonElement>(url)).GetArrayLength();
}
