using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace QuotesApi.Tests.Cancellation;

/// <summary>
/// Records the status code the server finally set for one request. Needed because a client
/// that cancels never sees the response, so the test has to read the 499 on the server side.
/// Registered through an IStartupFilter, so it is the outermost middleware and sees the
/// status after UseExceptionHandler has run.
/// </summary>
public sealed class ResponseStatusRecorder
{
    private readonly TaskCompletionSource<int> _status = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Func<HttpContext, bool> Matches { get; set; } = _ => false;

    public Task<int> Status => _status.Task;

    public sealed class StartupFilter(ResponseStatusRecorder recorder) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                try
                {
                    await nextMiddleware(context);
                }
                finally
                {
                    if (recorder.Matches(context))
                    {
                        recorder._status.TrySetResult(context.Response.StatusCode);
                    }
                }
            });
            next(app);
        };
    }
}
