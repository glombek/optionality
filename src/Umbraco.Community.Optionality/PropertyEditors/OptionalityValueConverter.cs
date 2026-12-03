using System.Collections.Concurrent;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;

namespace Umbraco.Community.Optionality.PropertyEditors;

public class OptionalityValueConverter : PropertyValueConverterBase
{
    private readonly IDataTypeService _dataTypeService;
    private readonly IPublishedContentTypeFactory _contentTypeFactory;
    private readonly PropertyValueConverterCollection _converters;

    // Keyed by the outer property's own data type id. Resolved once per data type and reused;
    // if a Data Type's wrapped inner editor is changed, the site needs restarting for this to pick it up
    // (matches Umbraco's own PublishedDataType immutability model - see its class remarks).
    private readonly ConcurrentDictionary<int, (IPublishedPropertyType? Inner, IPropertyValueConverter? Converter)> _innerCache = new();

    public OptionalityValueConverter(
        IDataTypeService dataTypeService,
        IPublishedContentTypeFactory contentTypeFactory,
        PropertyValueConverterCollection converters)
    {
        _dataTypeService = dataTypeService;
        _contentTypeFactory = contentTypeFactory;
        _converters = converters;
    }

    public override bool IsConverter(IPublishedPropertyType propertyType) =>
        propertyType.EditorAlias == Constants.PropertyEditors.OptionalityAlias;

    public override Type GetPropertyValueType(IPublishedPropertyType propertyType)
    {
        var (inner, innerConverter) = ResolveInner(propertyType);
        var innerType = inner is not null && innerConverter is not null
            ? innerConverter.GetPropertyValueType(inner)
            : typeof(object);
        return typeof(Optional<>).MakeGenericType(innerType);
    }

    public override PropertyCacheLevel GetPropertyCacheLevel(IPublishedPropertyType propertyType)
    {
        var (inner, innerConverter) = ResolveInner(propertyType);
        return inner is not null && innerConverter is not null
            ? innerConverter.GetPropertyCacheLevel(inner)
            : PropertyCacheLevel.Element;
    }

    public override object? ConvertSourceToIntermediate(IPublishedElement owner, IPublishedPropertyType propertyType, object? source, bool preview)
    {
        // Also reads values saved before the property was switched to Optionality (see README).
        (bool hasValue, object? value) = OptionalityDataValueEditor.ReadStored(source);
        return new OptionalityEnvelope(hasValue, value);
    }

    public override object? ConvertIntermediateToObject(
        IPublishedElement owner,
        IPublishedPropertyType propertyType,
        PropertyCacheLevel referenceCacheLevel,
        object? inter,
        bool preview)
    {
        var (inner, innerConverter) = ResolveInner(propertyType);
        var innerType = inner is not null && innerConverter is not null
            ? innerConverter.GetPropertyValueType(inner)
            : typeof(object);
        var optionalType = typeof(Optional<>).MakeGenericType(innerType);

        var envelope = inter as OptionalityEnvelope;
        if (envelope is null || !envelope.HasValue || inner is null || innerConverter is null)
        {
            return Activator.CreateInstance(optionalType, false, GetDefault(innerType));
        }

        try
        {
            var rawInnerSource = envelope.Value;
            var innerInter = innerConverter.ConvertSourceToIntermediate(owner, inner, rawInnerSource, preview);
            var result = innerConverter.ConvertIntermediateToObject(owner, inner, referenceCacheLevel, innerInter, preview);
            return Activator.CreateInstance(optionalType, true, result ?? GetDefault(innerType));
        }
        catch
        {
            // The wrapped Data Type may have changed since this value was saved (see README "Changing the wrapped Data Type").
            return Activator.CreateInstance(optionalType, true, GetDefault(innerType));
        }
    }

    private (IPublishedPropertyType? Inner, IPropertyValueConverter? Converter) ResolveInner(IPublishedPropertyType propertyType)
    {
        var dataTypeId = propertyType.DataType.Id;
        return _innerCache.GetOrAdd(dataTypeId, _ => ResolveInnerUncached(propertyType));
    }

    private (IPublishedPropertyType? Inner, IPropertyValueConverter? Converter) ResolveInnerUncached(IPublishedPropertyType propertyType)
    {
        if (propertyType.ContentType is null ||
            propertyType.DataType.ConfigurationObject is not OptionalityConfiguration config ||
            config.InnerDataTypeKey is not Guid key)
        {
            return (null, null);
        }

        var dataType = _dataTypeService.GetAsync(key).GetAwaiter().GetResult();
        if (dataType is null)
        {
            return (null, null);
        }

        var inner = _contentTypeFactory.CreatePropertyType(propertyType.ContentType, propertyType.Alias, dataType.Id, propertyType.Variations);
        var converter = _converters.FirstOrDefault(c => c.IsConverter(inner));
        return (inner, converter);
    }

    private static object? GetDefault(Type type) => type.IsValueType ? Activator.CreateInstance(type) : null;

    /// <summary>A stored value: whether it's set, and the wrapped editor's value in its stored form.</summary>
    private sealed record OptionalityEnvelope(bool HasValue, object? Value);
}
