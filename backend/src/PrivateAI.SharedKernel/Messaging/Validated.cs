namespace PrivateAI.SharedKernel.Messaging;

/// <summary>A response that says whether the input was refused.</summary>
public interface IValidated
{
    /// <summary>Why the input was refused, or <c>null</c> when the use case ran.</summary>
    InvalidInput? Invalid { get; }
}

/// <summary>Lets the pipeline make a refusal of any <see cref="Validated{T}"/> without knowing the T.</summary>
/// <typeparam name="TSelf">The response type itself.</typeparam>
public interface IValidated<TSelf> : IValidated
    where TSelf : IValidated<TSelf>
{
    static abstract TSelf Reject(InvalidInput invalid);
}

/// <summary>
/// The response of a use case with input rules: its result, or the input it refused. Bad input is expected, so it is
/// a value and not an exception (ADR-0004).
/// </summary>
/// <typeparam name="T">The result when the input was accepted.</typeparam>
public sealed class Validated<T> : IValidated<Validated<T>>
{
    private readonly T _value;

    internal Validated(T value, InvalidInput? invalid)
    {
        _value = value;
        Invalid = invalid;
    }

    public InvalidInput? Invalid { get; }

    /// <summary>The result. Check <see cref="Invalid"/> first.</summary>
    /// <exception cref="InvalidOperationException">The input was refused, so there is no result.</exception>
    public T Value => Invalid is null
        ? _value
        : throw new InvalidOperationException($"The input was refused (field '{Invalid.Field}'); there is no result.");

    static Validated<T> IValidated<Validated<T>>.Reject(InvalidInput invalid) => Validated.Reject<T>(invalid);
}

/// <summary>Creates <see cref="Validated{T}"/> responses.</summary>
public static class Validated
{
    public static Validated<T> Accept<T>(T value) => new(value, invalid: null);

    public static Validated<T> Reject<T>(InvalidInput invalid)
    {
        ArgumentNullException.ThrowIfNull(invalid);

        return new(default!, invalid);
    }
}
