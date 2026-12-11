using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using QuotesApi.Endpoints;

namespace QuotesApi.Tests.Integration;

/// <summary>
/// One request = one trace: a server span at the root, our own spans under it, EF Core spans under those,
/// and the same trace id on the response header and on every log line.
/// </summary>
[Collection(TelemetryCollection.Name)]
public class TracingTests
{
    [Fact]
    public async Task DeleteQuote_ProducesOneTrace_WithEfSpansNestedUnderTheCustomSpan()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var created = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada Lovelace", "Imagination is the discovering faculty."));
        var id = (await created.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetInt32();

        // Act
        var response = await client.DeleteAsync($"/api/quotes/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var traceId = response.Headers.GetValues("X-Trace-Id").Single();
        var spans = await SpansOfTraceAsync(factory, traceId);

        var server = spans.Single(s => s.Kind == ActivityKind.Server);
        server.GetTagItem("http.route").Should().Be("/api/quotes/{id:int}");
        server.GetTagItem("http.response.status_code").Should().Be(204);

        var delete = spans.Single(s => s.OperationName == "delete-quote");
        delete.ParentSpanId.Should().NotBe(default(ActivitySpanId), "it belongs to the request");
        spans.Select(s => s.SpanId).Should().Contain(delete.ParentSpanId);
        delete.GetTagItem("quote.id").Should().Be(id);
        delete.GetTagItem("quote.collections_affected").Should().Be(0);

        var efUnderDelete = spans.Where(s => s.Source.Name.Contains("EntityFrameworkCore") && s.ParentSpanId == delete.SpanId).ToList();
        efUnderDelete.Should().NotBeEmpty("each EF command inside the delete is a child span of delete-quote");
        efUnderDelete.Should().OnlyContain(s => s.Kind == ActivityKind.Client);
    }

    [Fact]
    public async Task Login_HasAVerifyPasswordSpan_WithNoTagsThatCouldIdentifyTheUser()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        await factory.SeedUserAsync();
        using var client = factory.NewClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = QuotesApiFactory.Email, password = QuotesApiFactory.Password });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var spans = await SpansOfTraceAsync(factory, response.Headers.GetValues("X-Trace-Id").Single());
        var verify = spans.Single(s => s.OperationName == "verify-password");
        verify.TagObjects.Should().BeEmpty();
        spans.SelectMany(s => s.TagObjects).Select(t => t.Value?.ToString()).Should().NotContain(QuotesApiFactory.Email);
    }

    [Fact]
    public async Task TraceIdOfTheSpans_IsTheTraceIdOnTheLogLines()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.GetAsync("/api/quotes/4242");

        // Assert
        var traceId = response.Headers.GetValues("X-Trace-Id").Single();
        var spans = await SpansOfTraceAsync(factory, traceId);
        spans.Should().Contain(s => s.Kind == ActivityKind.Server);
        factory.Logs.ForTrace(traceId).Should().Contain(e => e.MessageTemplate.Text == "GET /api/quotes/{QuoteId} not found");
    }

    /// <summary>
    /// The server span ends after the response is sent, so wait until it has been exported, then return every span
    /// of that trace (and only that trace: other test hosts in the process export into the same list).
    /// </summary>
    private static async Task<IReadOnlyList<Activity>> SpansOfTraceAsync(QuotesApiFactory factory, string traceId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            var spans = factory.Spans.ForTrace(traceId);
            if (spans.Any(s => s.Kind == ActivityKind.Server) || DateTime.UtcNow > deadline) return spans;
            await Task.Delay(20);
        }
    }
}
