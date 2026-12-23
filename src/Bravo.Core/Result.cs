using System;
using System.Diagnostics.CodeAnalysis;

namespace Bravo.Core;

// When Bravo moves to .NET 11, replace these types with unions.
/// <summary>
/// A success with no value. It converts to a <see cref="Result{TError}"/> with any type of error.
/// </summary>
internal readonly struct Result
{
    public static Result Success => default;
}

/// <summary>
/// The outcome of an operation that has no value to return: success, or the exception that explains the failure.
/// </summary>
internal sealed class Result<TError>
    where TError : Exception
{
    private readonly TError? _error;

    private Result()
    {
    }

    private Result(TError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        _error = error;
    }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => _error is null;

    /// <exception cref="InvalidOperationException">The operation succeeded.</exception>
    public TError? Error => _error ?? throw new InvalidOperationException("A successful result has no error.");

    public static implicit operator Result<TError>(Result success)
    {
        return new Result<TError>();
    }

    public static implicit operator Result<TError>(TError error)
    {
        return new Result<TError>(error);
    }
}

/// <summary>
/// The outcome of an operation that returns a value: the value, or the exception that explains the failure.
/// </summary>
internal sealed class Result<TValue, TError>
    where TValue : notnull
    where TError : Exception
{
    private readonly TError? _error;
    private readonly TValue? _value;

    private Result(TValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        _value = value;
    }

    private Result(TError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        _error = error;
    }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => _error is null;

    /// <exception cref="InvalidOperationException">The operation failed.</exception>
    public TValue? Value => IsSuccess
        ? _value
        : throw new InvalidOperationException("A failed result has no value.", _error);

    /// <exception cref="InvalidOperationException">The operation succeeded.</exception>
    public TError? Error => _error ?? throw new InvalidOperationException("A successful result has no error.");

    public static implicit operator Result<TValue, TError>(TValue value)
    {
        return new Result<TValue, TError>(value);
    }

    public static implicit operator Result<TValue, TError>(TError error)
    {
        return new Result<TValue, TError>(error);
    }
}
