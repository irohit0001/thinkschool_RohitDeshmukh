using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace QuotesApi.Tests.Cancellation;

/// <summary>
/// Pretends the database is very slow. While armed, a SQL command containing
/// <see cref="BlockWhenSqlContains"/> waits on <c>Task.Delay(Infinite, token)</c> before it runs.
/// The token here is the one EF Core received, so the wait ends only if the request's
/// CancellationToken was passed through every layer (endpoint → service → repository → EF).
/// If any layer drops it, the command keeps waiting and the test fails on its timeout.
/// </summary>
public sealed class BlockingCommandInterceptor : DbCommandInterceptor, IDisposable
{
    // Lets test cleanup end a wait that the request token never cancelled (the "token was dropped"
    // case), so the host can shut down and the test reports a failure instead of hanging.
    private readonly CancellationTokenSource _release = new();
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string? BlockWhenSqlContains { get; set; }

    /// <summary>Completes when a matching command starts waiting.</summary>
    public Task Reached => _reached.Task;

    /// <summary>Completes when the token EF passed to the command was cancelled.</summary>
    public Task ObservedCancellation => _cancelled.Task;

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken)
    {
        await BlockIfMatchingAsync(command, cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken)
    {
        await BlockIfMatchingAsync(command, cancellationToken);
        return result;
    }

    private async Task BlockIfMatchingAsync(DbCommand command, CancellationToken cancellationToken)
    {
        var marker = BlockWhenSqlContains;
        if (marker is null || !command.CommandText.Contains(marker, StringComparison.Ordinal))
        {
            return;
        }

        _reached.TrySetResult();
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _release.Token);
        try
        {
            await Task.Delay(Timeout.Infinite, wait.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _cancelled.TrySetResult();
            throw;
        }
    }

    public void Dispose()
    {
        // Cancel only: a command that starts after cleanup still links to this token.
        _release.Cancel();
    }
}
