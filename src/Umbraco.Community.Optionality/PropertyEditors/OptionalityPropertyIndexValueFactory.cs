#if !UMBRACO_19_OR_GREATER
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// Indexes a set value as the wrapped Data Type would unwrapped, and nothing when "Has value" is off,
/// so a kept draft can't be found by searching. Umbraco 19 uses OptionalityPropertyValueHandler instead.
/// </summary>
public class OptionalityPropertyIndexValueFactory(IDataTypeService dataTypeService, IShortStringHelper shortStringHelper)
    : IPropertyIndexValueFactory
{
    public IEnumerable<IndexValue> GetIndexValues(
        IProperty property,
        string? culture,
        string? segment,
        bool published,
        IEnumerable<string> availableCultures,
        IDictionary<Guid, IContentType> contentTypeDictionary)
    {
        // Umbraco replaces a page's whole index entry, so returning nothing also clears what was indexed before.
        return WrappedProperty.ForIndexing(property, culture, segment, published, dataTypeService, shortStringHelper) is { } wrapped
            ? wrapped.DataType.Editor!.PropertyIndexValueFactory.GetIndexValues(
                wrapped.Property, culture, segment, published, availableCultures, contentTypeDictionary)
            : [];
    }
}
#endif
