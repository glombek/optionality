using Umbraco.Cms.Core.Models.PublishedContent;

namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>
/// Overrides the empty value ("set to nothing") of some wrapped Data Types. Without one, a wrapped type's
/// empty value is what its Data Type's converter gives for no value, such as <c>""</c>, <c>0</c> or
/// an empty list, and a converter that gives <c>null</c> has none. An Optionality property whose
/// wrapped type has an empty value returns that type made nullable, with <c>null</c> for "not set";
/// one without returns <c>Optional&lt;T&gt;</c>.
/// </summary>
/// <remarks>
/// Register one with <c>builder.OptionalityEmptyValueProviders().Append&lt;MyProvider&gt;()</c> in a
/// composer: to give a type an empty value its converter doesn't, or to take away one that could be
/// mistaken for a real value (such as <c>DateTime.MinValue</c>). Match on the type, or on the wrapped
/// property type's editor or Data Type. The first provider with an answer is used, and the built-in
/// one is asked last. Changing which types have an empty value changes properties' types, so models
/// need regenerating.
/// </remarks>
public interface IOptionalityEmptyValueProvider
{
    /// <summary>
    /// Whether the wrapped Data Type has an empty value: <c>true</c> for <see cref="GetEmptyValue"/>'s,
    /// <c>false</c> for none, or <c>null</c> to leave it to its converter.
    /// </summary>
    /// <param name="wrapped">The wrapped Data Type's property type, with its editor alias and Data Type.</param>
    /// <param name="type">
    /// The wrapped Data Type's value type for Razor, or for the Content Delivery API. Generic
    /// arguments and array elements can be Models Builder placeholders (<c>ModelType</c>), so check
    /// the type's shape, without creating anything.
    /// </param>
    bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type);

    /// <summary>
    /// The empty value of <paramref name="type"/>, a real type, when <see cref="HasEmptyValue"/> is
    /// true. Called whenever a wrapped converter gives <c>null</c> for a value that's set.
    /// </summary>
    object GetEmptyValue(IPublishedPropertyType wrapped, Type type);
}
