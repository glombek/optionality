namespace Umbraco.Community.Optionality.PropertyEditors;

public readonly struct Optional<T>
{
    public bool HasValue { get; }

    public T? Value { get; }

    public Optional(bool hasValue, T? value)
    {
        HasValue = hasValue;
        Value = value;
    }

    public static Optional<T> None { get; } = new(false, default);

    public static Optional<T> Some(T value) => new(true, value);

    public static implicit operator T?(Optional<T> optional) => optional.Value;
}
