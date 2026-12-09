using System.Diagnostics.CodeAnalysis;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// A property value that an editor may or may not have set. <see cref="HasValue"/> tells "not set"
/// apart from a value that's set but empty, zero or false, which a plain <typeparamref name="T"/> can't.
/// </summary>
/// <example>
/// An override that falls back to another value when it isn't set:
/// <code>@(Model.TitleOverride.GetValueOrDefault(Model.Name))</code>
/// </example>
public readonly struct Optional<T> : IEquatable<Optional<T>>
{
    /// <summary>
    /// A value that's set (<paramref name="hasValue"/> true) or not. When it isn't set,
    /// <paramref name="value"/> is ignored and <see cref="Value"/> is the type's default, so every
    /// "not set" is the same.
    /// </summary>
    public Optional(bool hasValue, T? value)
    {
        HasValue = hasValue;
        Value = hasValue ? value : default;
    }

    /// <summary>Whether the editor set a value, even if it's empty, zero or false.</summary>
    public bool HasValue { get; }

    /// <summary>The value, when <see cref="HasValue"/> is true; otherwise the type's default.</summary>
    public T? Value { get; }

    public static Optional<T> None { get; } = new(false, default);

    public static Optional<T> Some(T value) => new(true, value);

    /// <summary>
    /// The value if it's set; otherwise <paramref name="fallback"/>. A value that's set to null stays
    /// null: the fallback is only for "not set".
    /// </summary>
    public T? GetValueOrDefault(T fallback) => HasValue ? Value : fallback;

    /// <summary>The value if it's set; otherwise the type's default.</summary>
    public T? GetValueOrDefault() => HasValue ? Value : default;

    /// <summary>
    /// Whether the value is set, giving the value if so. It can be true with a null value, when the
    /// value is set to null.
    /// </summary>
    public bool TryGetValue([MaybeNull] out T value)
    {
        value = HasValue ? Value : default;
        return HasValue;
    }

    /// <summary>
    /// Transforms the value if it's set, keeping "not set" as it is. A value that's set to null is
    /// still set, so <paramref name="map"/> is called with null for it.
    /// </summary>
    public Optional<TResult> Map<TResult>(Func<T, TResult> map) =>
        HasValue ? Optional<TResult>.Some(map(Value!)) : Optional<TResult>.None;

    /// <summary>The value's text, or nothing when it isn't set, so <c>@Model.Property</c> writes nothing for "not set".</summary>
    public override string ToString() => HasValue ? Value?.ToString() ?? string.Empty : string.Empty;

    public bool Equals(Optional<T> other) =>
        HasValue == other.HasValue && (!HasValue || EqualityComparer<T?>.Default.Equals(Value, other.Value));

    public override bool Equals(object? obj) => obj is Optional<T> other && Equals(other);

    public override int GetHashCode() => HasValue ? HashCode.Combine(true, Value) : 0;

    public static bool operator ==(Optional<T> left, Optional<T> right) => left.Equals(right);

    public static bool operator !=(Optional<T> left, Optional<T> right) => !left.Equals(right);

    /// <summary>
    /// The value, or the type's default when it isn't set. Explicit, so "not set" can't silently turn
    /// into a default value (which is the difference Optionality exists to keep). Prefer
    /// <see cref="GetValueOrDefault(T)"/> or <see cref="HasValue"/>.
    /// </summary>
    public static explicit operator T?(Optional<T> optional) => optional.Value;
}
