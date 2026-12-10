using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.PropertyEditors.DeliveryApi;
using Umbraco.Cms.Core.Services;

namespace Umbraco.Community.Optionality.PropertyEditors;

public class OptionalityValueConverter : PropertyValueConverterBase, IDeliveryApiPropertyValueConverter
{
    private readonly IDataTypeService _dataTypeService;
    private readonly IPublishedContentTypeFactory _contentTypeFactory;
    private readonly PropertyValueConverterCollection _converters;
    private readonly ILogger<OptionalityValueConverter> _logger;

    // Keyed by the outer published property type, not its Data Type id: several properties can share
    // one Optionality Data Type with different content types, aliases and variations, and each needs
    // its own inner property type. Umbraco builds new published property types when their Data Type
    // changes, so an entry never outlives the Data Type it was resolved from, and goes with its
    // property type.
    private readonly ConditionalWeakTable<IPublishedPropertyType, InnerResolution> _innerCache = new();

    public OptionalityValueConverter(
        IDataTypeService dataTypeService,
        IPublishedContentTypeFactory contentTypeFactory,
        PropertyValueConverterCollection converters,
        ILogger<OptionalityValueConverter> logger)
    {
        _dataTypeService = dataTypeService;
        _contentTypeFactory = contentTypeFactory;
        _converters = converters;
        _logger = logger;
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
        if (source is not string raw || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<OptionalityEnvelope>(raw);
        }
        catch (JsonException)
        {
            return null;
        }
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
            var rawInnerSource = ToRawSourceValue(envelope.Value);
            var innerInter = innerConverter.ConvertSourceToIntermediate(owner, inner, rawInnerSource, preview);
            var result = innerConverter.ConvertIntermediateToObject(owner, inner, referenceCacheLevel, innerInter, preview);
            return Activator.CreateInstance(optionalType, true, result ?? GetDefault(innerType));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Usually a value saved under a different wrapped Data Type (see README "Changing the wrapped
            // Data Type"). It's still set, so report it as set, with the wrapped type's default value.
            _logger.LogWarning(
                ex,
                "Couldn't convert the Optionality value of {Alias} on {Owner} with its wrapped Data Type; using the default value",
                propertyType.Alias,
                owner.Key);
            return Activator.CreateInstance(optionalType, true, GetDefault(innerType));
        }
    }

    // Content Delivery API: always { "hasValue": bool, "value": … }, so a headless client can tell
    // "not set" from an empty value, which a plain null couldn't. An unset value's kept draft isn't
    // exposed. The value is the wrapped Data Type's own Delivery API output, via the inner property
    // type, so Umbraco's choice of converter, and expansion of pickers and blocks, apply as usual.

    public PropertyCacheLevel GetDeliveryApiPropertyCacheLevel(IPublishedPropertyType propertyType) =>
        ResolveInner(propertyType).Inner?.DeliveryApiCacheLevel ?? PropertyCacheLevel.Element;

    public PropertyCacheLevel GetDeliveryApiPropertyCacheLevelForExpansion(IPublishedPropertyType propertyType) =>
        ResolveInner(propertyType).Inner?.DeliveryApiCacheLevelForExpansion ?? PropertyCacheLevel.Element;

    public Type GetDeliveryApiPropertyValueType(IPublishedPropertyType propertyType) => typeof(OptionalityDeliveryApiValue);

    public object? ConvertIntermediateToDeliveryApiObject(
        IPublishedElement owner,
        IPublishedPropertyType propertyType,
        PropertyCacheLevel referenceCacheLevel,
        object? inter,
        bool preview,
        bool expanding)
    {
        var envelope = inter as OptionalityEnvelope;
        if (envelope is null || !envelope.HasValue)
        {
            return new OptionalityDeliveryApiValue(false, null);
        }

        var (inner, _) = ResolveInner(propertyType);
        if (inner is null)
        {
            return new OptionalityDeliveryApiValue(true, null);
        }

        try
        {
            var innerInter = inner.ConvertSourceToInter(owner, ToRawSourceValue(envelope.Value), preview);
            return new OptionalityDeliveryApiValue(true, inner.ConvertInterToDeliveryApiObject(owner, referenceCacheLevel, innerInter, preview, expanding));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // As for Razor: still set, but with no value the wrapped Data Type could read.
            _logger.LogWarning(
                ex,
                "Couldn't convert the Optionality value of {Alias} on {Owner} with its wrapped Data Type for the Delivery API; using null",
                propertyType.Alias,
                owner.Key);
            return new OptionalityDeliveryApiValue(true, null);
        }
    }

    private (IPublishedPropertyType? Inner, IPropertyValueConverter? Converter) ResolveInner(IPublishedPropertyType propertyType)
    {
        var resolution = _innerCache.GetValue(propertyType, p => new InnerResolution(ResolveInnerUncached(p)));
        return (resolution.Inner, resolution.Converter);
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

    // Maps the envelope's JSON-encoded inner value back to the CLR shape the inner editor's own
    // converter expects as "source" (i.e. what it would normally read from raw DB storage):
    // scalars stay scalars, objects/arrays are re-serialized to their JSON text form.
    private static object? ToRawSourceValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        // Boxed separately: as one conditional expression, a long would be widened to decimal.
        JsonValueKind.Number => value.TryGetInt64(out var l) ? (object)l : value.GetDecimal(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Object or JsonValueKind.Array => value.GetRawText(),
        _ => null,
    };

    private sealed class InnerResolution((IPublishedPropertyType? Inner, IPropertyValueConverter? Converter) resolved)
    {
        public IPublishedPropertyType? Inner { get; } = resolved.Inner;

        public IPropertyValueConverter? Converter { get; } = resolved.Converter;
    }

    private class OptionalityEnvelope
    {
        [JsonPropertyName("hasValue")]
        public bool HasValue { get; set; }

        [JsonPropertyName("value")]
        public JsonElement Value { get; set; }
    }
}

/// <summary>An Optionality property's value in the Content Delivery API.</summary>
/// <param name="HasValue">Whether a value has been set (as opposed to left unset).</param>
/// <param name="Value">The wrapped Data Type's Delivery API value, or null when not set.</param>
public record OptionalityDeliveryApiValue(bool HasValue, object? Value);
