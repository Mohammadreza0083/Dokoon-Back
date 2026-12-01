namespace Dokoon.SharedKernel;

public interface IResultBase
{
    bool IsSuccess { get; }
    bool IsFailure { get; }
    Error Error { get; }
}

/// <summary>Lets generic pipeline code build a failed result without reflection.</summary>
public interface IFailureFactory<TSelf> where TSelf : IFailureFactory<TSelf>
{
    static abstract TSelf Failure(Error error);
}

public readonly record struct Result : IResultBase, IFailureFactory<Result>
{
    private readonly Error? _error;
    private readonly bool _success;

    private Result(bool success, Error? error)
    {
        _success = success;
        _error = error;
    }

    public bool IsSuccess => _success;
    public bool IsFailure => !_success;
    public Error Error => !_success && _error is not null
        ? _error
        : throw new InvalidOperationException("A successful result has no error.");

    public static Result Success() => new(true, null);

    public static Result Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(false, error);
    }

    public static implicit operator Result(Error error) => Failure(error);
}

public readonly record struct Result<T> : IResultBase, IFailureFactory<Result<T>>
{
    private readonly T? _value;
    private readonly Error? _error;
    private readonly bool _success;

    private Result(bool success, T? value, Error? error)
    {
        _success = success;
        _value = value;
        _error = error;
    }

    public bool IsSuccess => _success;
    public bool IsFailure => !_success;
    public T Value => _success ? _value! : throw new InvalidOperationException("A failed result has no value.");
    public Error Error => !_success && _error is not null
        ? _error
        : throw new InvalidOperationException("A successful result has no error.");

    public static Result<T> Success(T value) => new(true, value, null);

    public static Result<T> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(false, default, error);
    }

    public static implicit operator Result<T>(T value) => Success(value);
    public static implicit operator Result<T>(Error error) => Failure(error);
}
