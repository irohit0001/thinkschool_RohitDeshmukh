using System.Net;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QuotesApi.Extensions;
using QuotesApi.Tests.Unit.Fakes;
using Xunit.Abstractions;

namespace QuotesApi.Tests.Unit.Infrastructure;

/// <summary>
/// The "entra-metadata" client is the API's only outbound HTTP call. These tests replace the network with
/// a scripted handler, force transient failures, and check the resilience pipeline retries and logs them.
/// </summary>
public sealed class EntraMetadataResilienceTests(ITestOutputHelper output)
{
    private const string MetadataUrl = "https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration";

    private readonly CapturingLoggerProvider _logs = new();

    private HttpClient CreateClient(ScriptedHttpHandler network)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(_logs).SetMinimumLevel(LogLevel.Debug));
        services.AddEntraMetadataClient()
            .ConfigurePrimaryHttpMessageHandler(() => network); // the resilience handler stays in front of it
        return services.BuildServiceProvider()
            .GetRequiredService<IHttpClientFactory>()
            .CreateClient(ResilienceExtensions.EntraMetadataClient);
    }

    /// <summary>The retry warnings, also written to the test output (dotnet test --logger "console;verbosity=detailed").</summary>
    private List<string> RetryLogs()
    {
        var retries = _logs.Entries
            .Where(e => e.Category == ResilienceExtensions.LoggerCategory && e.Level == LogLevel.Warning)
            .Select(e => e.Message)
            .ToList();
        retries.ForEach(m => output.WriteLine($"warn: {ResilienceExtensions.LoggerCategory}: {m}"));
        return retries;
    }

    [Fact]
    public async Task TwoTransientFailures_ThenSuccess_IsRetried_AndEachRetryIsLogged()
    {
        var network = new ScriptedHttpHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);

        var response = await CreateClient(network).GetAsync(MetadataUrl);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "the third attempt succeeds");
        network.Calls.Should().Be(3);
        RetryLogs().Should().HaveCount(2, "one warning per retry, never silent")
            .And.AllSatisfy(m => m.Should().Contain("503"));
    }

    [Fact]
    public async Task FailureThatDoesNotGoAway_IsRetried3Times_ThenTheFailureIsReturned()
    {
        var network = new ScriptedHttpHandler(HttpStatusCode.ServiceUnavailable);

        var response = await CreateClient(network).GetAsync(MetadataUrl);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable, "the failure surfaces, it is not swallowed");
        network.Calls.Should().Be(4, "1 attempt + 3 retries");
        RetryLogs().Should().HaveCount(3);
    }

    [Fact]
    public async Task NotFound_IsNotTransient_SoItIsNotRetried()
    {
        var network = new ScriptedHttpHandler(HttpStatusCode.NotFound);

        var response = await CreateClient(network).GetAsync(MetadataUrl);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        network.Calls.Should().Be(1, "asking again would not change a 404");
        RetryLogs().Should().BeEmpty();
    }

    [Fact]
    public async Task EntraScheme_UsesTheResilientClient_AsItsBackchannel()
    {
        var network = new ScriptedHttpHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = Convert.ToBase64String(new byte[32]),
            ["Jwt:Issuer"] = "QuotesApi",
            ["Jwt:Audience"] = "QuotesApi.Clients",
            ["Entra:TenantId"] = Guid.NewGuid().ToString(),
            ["Entra:Audience"] = "api://quotes",
        }).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddQuotesAuthentication(configuration);
        services.AddHttpClient(ResilienceExtensions.EntraMetadataClient).ConfigurePrimaryHttpMessageHandler(() => network);

        var backchannel = services.BuildServiceProvider()
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemes.Entra)
            .Backchannel;

        // A bare HttpClient (what JwtBearer creates by default) would return the 503 after one call.
        var response = await backchannel.GetAsync(MetadataUrl);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "the Backchannel retried the 503");
        network.Calls.Should().Be(2);
    }
}
