#if UMBRACO_19_OR_GREATER
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Search.Indexing;
using Umbraco.Cms.Core.Search.Indexing.Collection;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// Indexes a set value as the wrapped Data Type's own handler would unwrapped, and nothing when
/// "Has value" is off, so a kept draft can't be found by searching. Umbraco finds it by itself.
/// </summary>
public class OptionalityPropertyValueHandler(
    IDataTypeService dataTypeService,
    IShortStringHelper shortStringHelper,
    IServiceProvider serviceProvider)
    : IPropertyValueHandler
{
    public bool CanHandle(IPropertyType propertyType) =>
        propertyType.PropertyEditorAlias == Constants.PropertyEditors.OptionalityAlias;

    public IEnumerable<IndexField> GetIndexFields(
        IProperty property,
        string? culture,
        string? segment,
        bool published,
        IContentBase contentContext)
    {
        if (WrappedProperty.ForIndexing(property, culture, segment, published, dataTypeService, shortStringHelper) is not { } wrapped)
        {
            return [];
        }

        IProperty innerProperty = wrapped.Property;

        // Resolved here, as the collection holds this handler too.
        IPropertyValueHandler? innerHandler = serviceProvider
            .GetRequiredService<PropertyValueHandlerCollection>()
            .GetPropertyValueHandler(innerProperty.PropertyType);

        return innerHandler?.GetIndexFields(innerProperty, culture, segment, published, contentContext) ?? [];
    }
}
#endif
