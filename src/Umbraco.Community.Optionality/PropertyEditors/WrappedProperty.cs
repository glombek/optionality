using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>An Optionality property's value as a property of the wrapped Data Type, for indexing.</summary>
internal static class WrappedProperty
{
    /// <summary>
    /// The wrapped Data Type's property holding the set value, or <c>null</c> when "Has value" is off or
    /// there's nothing that can index it, so a kept draft can't be found by searching.
    /// </summary>
    public static (IDataType DataType, IProperty Property)? ForIndexing(
        IProperty property,
        string? culture,
        string? segment,
        bool published,
        IDataTypeService dataTypeService,
        IShortStringHelper shortStringHelper)
    {
        (bool hasValue, object? storedInner) = OptionalityDataValueEditor.ReadStored(property.GetValue(culture, segment, published));
        if (!hasValue || WrappedDataType(property, dataTypeService) is not { Editor: { } innerEditor } inner)
        {
            return null;
        }

        // Umbraco doesn't index a property whose editor isn't installed, but gives its Data Type this stand-in.
        if (innerEditor is MissingPropertyEditor)
        {
            return null;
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
            return null;
        }

        if (published && innerProperty.PropertyType.SupportsPublishing)
        {
            innerProperty.PublishValues();
        }

        return (inner, innerProperty);
    }

    private static IDataType? WrappedDataType(IProperty property, IDataTypeService dataTypeService)
    {
        IDataType? outer = dataTypeService.GetAsync(property.PropertyType.DataTypeKey).GetAwaiter().GetResult();
        return outer?.ConfigurationObject is OptionalityConfiguration { InnerDataTypeKey: Guid innerKey }
            ? dataTypeService.GetAsync(innerKey).GetAwaiter().GetResult()
            : null;
    }
}
