using System.Diagnostics.CodeAnalysis;

namespace Fdd.Core.Abstractions;

public enum ErrorKind
{
    /// <summary>The input is malformed or incomplete.</summary>
    Invalid,
    /// <summary>The thing asked for does not exist.</summary>
    NotFound,
    /// <summary>The caller is not allowed to do this.</summary>
    Denied,
    /// <summary>Not allowed in the current state (wrong status, stale version, already claimed).</summary>
    Conflict,
}

public sealed record Error(ErrorKind Kind, string Message)
{
    public static Error Invalid(string message) => new(ErrorKind.Invalid, message);
    public static Error NotFound(string message) => new(ErrorKind.NotFound, message);
    public static Error Denied(string message) => new(ErrorKind.Denied, message);
    public static Error Conflict(string message) => new(ErrorKind.Conflict, message);
}

/// <summary>
/// Lets generic code (the pipeline behaviors) build a failed result of any result type.
/// </summary>
public interface IFailable<TSelf> where TSelf : IFailable<TSelf>
{
    static abstract TSelf Failure(Error error);
}

/// <summary>
/// The outcome of a command or domain operation. Expected failures are values, not exceptions.
/// Return an <see cref="Error"/> directly: it converts to a failed result.
/// </summary>
public class Result : IFailable<Result>
{
    private static readonly Result Success = new(null);

    protected Result(Error? error) => Error = error;

    public Error? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static Result Ok() => Success;

    public static Result<T> Ok<T>(T value) => new(value);

    public static Result Failure(Error error) => new(error);

    public static implicit operator Result(Error error) => new(error);

    public override string ToString() => IsSuccess ? "Ok" : $"{Error.Kind}: {Error.Message}";
}

public sealed class Result<T> : Result, IFailable<Result<T>>
{
    private readonly T? _value;

    internal Result(T value) : base(null) => _value = value;

    private Result(Error error) : base(error) { }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Result has no value: {Error}");

    public static new Result<T> Failure(Error error) => new(error);

    public static implicit operator Result<T>(T value) => new(value);

    public static implicit operator Result<T>(Error error) => new(error);
}
