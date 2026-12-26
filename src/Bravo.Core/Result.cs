using System;
using System.Diagnostics.CodeAnalysis;

namespace Bravo.Core;

// When Bravo moves to .NET 11, replace these types with unions.
/// <summary>
/// Represents the outcome of an operation: a success or an error.
/// </summary>
internal class Result
{
    private protected Result(Error? error)
    {
        Error = error;
    }

    public static Result Success { get; } = new(error: null);

    public Error? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static implicit operator Result(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new Result(error);
    }
}

/// <summary>
/// Represents the outcome of an operation that returns a value.
/// </summary>
internal sealed class Result<T> : Result
    where T : notnull
{
    private readonly T? _value;

    private Result(T? value, Error? error)
        : base(error)
    {
        _value = value;
    }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"A failed result has no value. {Error.Message}", Error.Exception);

    public static implicit operator Result<T>(T value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return new Result<T>(value, error: null);
    }

    public static implicit operator Result<T>(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new Result<T>(value: default, error);
    }
}
