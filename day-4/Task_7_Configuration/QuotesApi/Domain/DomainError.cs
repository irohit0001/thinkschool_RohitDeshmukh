namespace QuotesApi.Domain;

/// <summary>
/// A broken business rule, returned as a value instead of thrown.
/// <paramref name="Field"/> names the input that caused it (e.g. "Text"), so the web layer
/// can report errors per field without the domain knowing about HTTP.
/// </summary>
public sealed record DomainError(DomainErrorCode Code, string Message, string? Field = null)
{
    /// <summary>For callers that cannot handle a failure locally and want the exception path.</summary>
    public DomainException ToException() => new(Code, Message);

    public override string ToString() => Field is null ? $"{Code}: {Message}" : $"{Code} ({Field}): {Message}";
}
