namespace UNIO.Shared;

public enum ErrorType { Failure, Validation, NotFound, Conflict, Forbidden, Unauthorized }

public sealed record Error(string Code, string Message, ErrorType Type = ErrorType.Failure, IReadOnlyDictionary<string, string[]>? Details = null)
{
    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);
    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
}

public class Result
{
    protected Result(bool ok, Error? error)
    {
        if (ok == (error is not null)) throw new ArgumentException("A result is either successful or carries an error.", nameof(error));
        IsSuccess = ok;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error? Error { get; }

    public static Result Success() => new(true, null);
    public static Result Failure(Error error) => new(false, error);
    public static Result<T> Success<T>(T value) => new(value, null);
    public static implicit operator Result(Error error) => Failure(error);
    public static Result<T> Failure<T>(Error error) => new(default, error);
}

public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, Error? error) : base(error is null, error) => _value = value;

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException("Cannot read the value of a failed result.");

    public static implicit operator Result<T>(T value) => Success(value);
    public static implicit operator Result<T>(Error error) => Failure<T>(error);
}
