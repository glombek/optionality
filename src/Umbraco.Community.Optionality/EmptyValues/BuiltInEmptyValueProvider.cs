using Umbraco.Cms.Core.Models.PublishedContent;

namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>
/// Built-in Data Types with no empty value, which return <c>Optional&lt;T&gt;</c>. Every other Data
/// Type's empty value is what its converter gives for no value.
/// </summary>
public class BuiltInEmptyValueProvider : IOptionalityEmptyValueProvider
{
    // Their converters give their minimum value or zero for no value, which looks like a real one.
    private static readonly HashSet<Type> DatesAndTimes =
    [
        typeof(DateTime),
        typeof(DateTimeOffset),
        typeof(DateOnly),
        typeof(TimeOnly),
        typeof(TimeSpan),
    ];

    // With nothing selected, these give null, as a plain property does: never "".
    private static readonly HashSet<string> NothingSelectedIsNull =
    [
        Umbraco.Cms.Core.Constants.PropertyEditors.Aliases.RadioButtonList,
    ];

    public bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type) =>
        DatesAndTimes.Contains(Nullable.GetUnderlyingType(type) ?? type) || NothingSelectedIsNull.Contains(wrapped.EditorAlias)
            ? false
            : null;

    public object GetEmptyValue(IPublishedPropertyType wrapped, Type type) =>
        throw new ArgumentException($"{wrapped.EditorAlias} has no empty value.", nameof(wrapped));
}
