namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>
/// Gives the empty value ("set to nothing") for some wrapped types, such as <c>""</c> for a string.
/// An Optionality property whose wrapped type has an empty value returns that type made nullable,
/// with <c>null</c> for "not set"; one without returns <c>Optional&lt;T&gt;</c>.
/// </summary>
/// <remarks>
/// Register one with <c>builder.OptionalityEmptyValueProviders().Append&lt;MyProvider&gt;()</c> in a
/// composer, so a package's own types return <c>T?</c>. The first provider that has an empty value
/// for a type is used. Only give a value that can't be mistaken for a real one: an "empty" link or
/// image, for example, would look set to something. Changing which types have an empty value changes
/// properties' types, so models need regenerating.
/// </remarks>
public interface IOptionalityEmptyValueProvider
{
    /// <summary>Whether this provider has an empty value for <paramref name="type"/>.</summary>
    /// <param name="type">
    /// The wrapped Data Type's value type for Razor, or for the Content Delivery API. Generic
    /// arguments and array elements can be Models Builder placeholders (<c>ModelType</c>), so check
    /// the type's shape, without creating anything.
    /// </param>
    bool HasEmptyValue(Type type);

    /// <summary>
    /// The empty value for <paramref name="type"/>, a real type, when <see cref="HasEmptyValue"/> is
    /// true for it. Called whenever a wrapped converter gives <c>null</c> for a value that's set.
    /// </summary>
    object GetEmptyValue(Type type);
}
