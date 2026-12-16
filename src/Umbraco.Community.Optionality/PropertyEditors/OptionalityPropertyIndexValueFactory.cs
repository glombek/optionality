using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// Indexes a set value as the wrapped Data Type would unwrapped, and nothing when "Has value" is off,
/// so a kept draft can't be found by searching.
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
        (bool hasValue, object? storedInner) = OptionalityDataValueEditor.ReadStored(property.GetValue(culture, segment, published));
        if (!hasValue || WrappedDataType(property) is not { Editor: { } innerEditor } inner)
        {
            return [];
        }

        // Umbraco doesn't index a property whose editor isn't installed, but gives its Data Type this stand-in.
        if (innerEditor is MissingPropertyEditor)
        {
            return [];
        }

        var innerProperty = new Property(new PropertyType(shortStringHelper, inner, property.Alias)
        {
            Variations = property.PropertyType.Variations,
            SupportsPublishing = property.PropertyType.SupportsPublishing,
        });

        try
        {
            innerProperty.SetValue(storedInner, culture, segment);
        }
        catch (InvalidOperationException)
        {
            // The value was saved under a Data Type with a different storage type, e.g. text now wrapped
            // as a Numeric. Throwing would stop the rest of the content being indexed.
            return [];
        }

        if (published && innerProperty.PropertyType.SupportsPublishing)
        {
            innerProperty.PublishValues();
        }

        return innerEditor.PropertyIndexValueFactory.GetIndexValues(
            innerProperty, culture, segment, published, availableCultures, contentTypeDictionary);
    }

    private IDataType? WrappedDataType(IProperty property)
    {
        IDataType? outer = dataTypeService.GetAsync(property.PropertyType.DataTypeKey).GetAwaiter().GetResult();
        return outer?.ConfigurationObject is OptionalityConfiguration { InnerDataTypeKey: Guid innerKey }
            ? dataTypeService.GetAsync(innerKey).GetAwaiter().GetResult()
            : null;
    }
}
