using System.Net;
using System.Net.Http.Json;
using QuotesApi.Endpoints;
using Serilog.Events;

namespace QuotesApi.Tests.Integration;

/// <summary>
/// Every log line written while a request is handled carries the same TraceId, the caller gets that id back
/// in X-Trace-Id, and the values in a message are stored as properties, not baked into the text.
/// </summary>
public class CorrelationLoggingTests
{
    [Fact]
    public async Task PostQuote_EveryLogLineOfTheRequest_SharesTheTraceIdReturnedInTheHeader()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada Lovelace", "That brain of mine is something more than merely mortal."));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var traceId = response.Headers.GetValues("X-Trace-Id").Single();
        traceId.Should().MatchRegex("^[0-9a-f]{32}$", "it is the W3C trace id OpenTelemetry will use too");

        var lines = factory.Logs.ForTrace(traceId);
        lines.Select(l => l.MessageTemplate.Text).Should().Contain(new[]
        {
            "Inserted quote {QuoteId} by {Author}",                  // repository
            "POST /api/quotes created quote {QuoteId}",              // endpoint
        });
        // UseSerilogRequestLogging writes one summary line per request, inside the same TraceId.
        var summary = await factory.Logs.WaitForAsync(e =>
            CapturedLogs.HasTraceId(e, traceId) && e.Properties.ContainsKey("StatusCode"));
        summary.Properties["RequestPath"].ToString().Should().Be("\"/api/quotes\"");
        summary.Properties["StatusCode"].Should().BeOfType<ScalarValue>().Which.Value.Should().Be(201);
    }

    [Fact]
    public async Task TwoRequests_GetDifferentTraceIds_AndTheirLinesDoNotMix()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var first = await client.GetAsync("/api/quotes/999");
        var second = await client.GetAsync("/api/quotes/998");

        // Assert
        var a = first.Headers.GetValues("X-Trace-Id").Single();
        var b = second.Headers.GetValues("X-Trace-Id").Single();
        a.Should().NotBe(b);
        factory.Logs.ForTrace(a).Should().OnlyContain(e => !RendersId(e, 998));
        factory.Logs.ForTrace(b).Should().OnlyContain(e => !RendersId(e, 999));
    }

    [Fact]
    public async Task IncomingTraceparent_IsContinued_SoCallerAndApiLogsShareOneId()
    {
        // Arrange: a caller (another service, an API gateway) already started a trace.
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();
        const string callerTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/quotes/999");
        request.Headers.Add("traceparent", $"00-{callerTraceId}-00f067aa0ba902b7-01");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        response.Headers.GetValues("X-Trace-Id").Single().Should().Be(callerTraceId);
        factory.Logs.ForTrace(callerTraceId).Should().NotBeEmpty();
    }

    [Fact]
    public async Task LogValues_AreStructuredProperties_NotJustText()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.GetAsync("/api/quotes/4242");

        // Assert: the id can be queried as a field (QuoteId = 4242), not only found by searching the text.
        var traceId = response.Headers.GetValues("X-Trace-Id").Single();
        var notFound = factory.Logs.ForTrace(traceId).Single(e => e.MessageTemplate.Text == "GET /api/quotes/{QuoteId} not found");
        notFound.Properties["QuoteId"].Should().BeOfType<ScalarValue>().Which.Value.Should().Be(4242);
    }

    private static bool RendersId(LogEvent e, int id) =>
        e.Properties.TryGetValue("QuoteId", out var v) && v is ScalarValue { Value: int i } && i == id;
}
