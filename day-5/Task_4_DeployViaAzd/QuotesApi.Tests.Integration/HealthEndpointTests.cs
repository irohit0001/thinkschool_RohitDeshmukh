using System.Net;

namespace QuotesApi.Tests.Integration;

public class HealthEndpointTests
{
    [Fact]
    public async Task GetHealth_NoToken_Returns200Healthy()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.GetAsync("/health");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }
}
