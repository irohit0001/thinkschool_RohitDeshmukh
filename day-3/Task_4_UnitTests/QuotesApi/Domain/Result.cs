using System.Diagnostics.CodeAnalysis;

namespace QuotesApi.Domain;

/// <summary>
/// Either a value or one or more <see cref="DomainError"/>s, never both and never neither.
/// Reading <see cref="Value"/> on a failure (or <see cref="Error"/> on a success) is a programming
/// error and throws <see cref="InvalidOperationException"/>, so a failure can't be silently ignored.
/// </summary>
public sealed class Result<T>
{
    private readonly T? _value;
    private readonly IReadOnlyList<DomainError> _errors;

    private Result(T value)
    {
        _value = value;
        _errors = [];
        IsSuccess = true;
    }

    private Result(IReadOnlyList<DomainError> errors)
    {
        _errors = errors;
        IsSuccess = false;
    }

    [MemberNotNullWhen(true, nameof(_value))]
    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public T Value => IsSuccess
        ? _value
        : throw new InvalidOperationException($"Cannot read Value of a failed result. First error: {_errors[0]}");

    /// <summary>All errors; empty on success.</summary>
    public IReadOnlyList<DomainError> Errors => _errors;

    /// <summary>The first error. Throws on success.</summary>
    public DomainError Error => IsFailure
        ? _errors[0]
        : throw new InvalidOperationException("Cannot read Error of a successful result.");

    public static Result<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Result<T>(value);
    }

    public static Result<T> Failure(DomainError error, params DomainError[] more)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result<T>([error, .. more]);
    }

    public static Result<T> Failure(IEnumerable<DomainError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var list = errors.ToArray();
        if (list.Length == 0)
        {
            throw new ArgumentException("A failed result needs at least one error.", nameof(errors));
        }

        return new Result<T>(list);
    }

    public static implicit operator Result<T>(T value) => Success(value);

    public static implicit operator Result<T>(DomainError error) => Failure(error);

    public bool TryGetValue([MaybeNullWhen(false)] out T value)
    {
        value = _value;
        return IsSuccess;
    }

    public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<IReadOnlyList<DomainError>, TOut> onFailure) =>
        IsSuccess ? onSuccess(_value) : onFailure(_errors);

    /// <summary>Bridges to the exception style used by aggregates such as Collection.</summary>
    public T GetValueOrThrow() => IsSuccess ? _value : throw _errors[0].ToException();

    public override string ToString() =>
        IsSuccess ? $"Success({_value})" : $"Failure({string.Join("; ", _errors)})";
}
