using System.Net;

namespace QuotesApi.Tests.Unit.Fakes;

/// <summary>
/// Stands in for the network. Answers each call with the next scripted status code
/// (the last one repeats) and counts how many calls actually reached "the server".
/// </summary>
public sealed class ScriptedHttpHandler(params HttpStatusCode[] script) : HttpMessageHandler
{
    private int _calls;

    public int Calls => _calls;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var n = Interlocked.Increment(ref _calls);
        var status = script[Math.Min(n, script.Length) - 1];
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("{}") });
    }
}
