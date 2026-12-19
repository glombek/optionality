using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.PropertyEditors.DeliveryApi;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.EmptyValues;

namespace Umbraco.Community.Optionality.PropertyEditors;

public class OptionalityValueConverter : PropertyValueConverterBase, IDeliveryApiPropertyValueConverter
{
    private readonly IDataTypeService _dataTypeService;
    private readonly IPublishedContentTypeFactory _contentTypeFactory;
    private readonly ILogger<OptionalityValueConverter> _logger;
    private readonly EditorEmptyValues _emptyValues;
    private readonly bool _alwaysReturnOptional;

    // Keyed by the outer published property type, not its Data Type id: several properties can share
    // one Optionality Data Type with different content types, aliases and variations, and each needs
    // its own inner property type. Umbraco builds new published property types when their Data Type
    // changes, so an entry never outlives the Data Type it was resolved from, and goes with its
    // property type.
    private readonly ConditionalWeakTable<IPublishedPropertyType, InnerResolution> _innerCache = new();

    public OptionalityValueConverter(
        IDataTypeService dataTypeService,
        IPublishedContentTypeFactory contentTypeFactory,
        ILogger<OptionalityValueConverter> logger,
        EditorEmptyValues emptyValues,
        IOptions<OptionalitySettings> settings)
    {
        _dataTypeService = dataTypeService;
        _contentTypeFactory = contentTypeFactory;
        _logger = logger;
        _emptyValues = emptyValues;

        // Read once: it decides properties' types, so changing it means regenerating models anyway.
        _alwaysReturnOptional = settings.Value.AlwaysReturnOptional;
    }

    public override bool IsConverter(IPublishedPropertyType propertyType) =>
        propertyType.EditorAlias == Constants.PropertyEditors.OptionalityAlias;

    /// <summary>Whether the property is set, which decides whether Umbraco's fallbacks run. Set to nothing is still a value.</summary>
    public override bool? IsValue(object? value, PropertyValueLevel level) => level switch
    {
        // Left to the next level, where the stored value has been parsed and cached.
        PropertyValueLevel.Source => null,

        // A set value is left to the next level, as it still reads as not set when its wrapped Data Type is missing.
        PropertyValueLevel.Inter => value is OptionalityEnvelope { HasValue: true } ? null : false,
        PropertyValueLevel.Object => value is not null,
        _ => base.IsValue(value, level),
    };

    // The wrapped Data Type is read through an inner published property type, made by Umbraco's own
    // factory as if the property used the wrapped Data Type directly. Its value type, cache level and
    // conversions are the wrapped Data Type's, with Umbraco's own choice of converter (e.g. a specific
    // converter wins over a [DefaultPropertyValueConverter]), so Optionality never picks one itself.

    // Return types (see README): "not set" is null. When the wrapped Data Type has an empty value (what
    // its converter gives for no value, e.g. "", an empty list, false or 0; see EditorEmptyValues), the
    // property is that type made nullable, and a wrapped converter's null becomes the empty value, so
    // null always means "not set". Otherwise null can't
    // tell "not set" from "set to nothing", so the property is an Optional<T>, which is null when not
    // set and holds the value (maybe null) when set. Optionality:AlwaysReturnOptional makes every
    // property an Optional<T>.

    public override Type GetPropertyValueType(IPublishedPropertyType propertyType)
    {
        IPublishedPropertyType? inner = ResolveInner(propertyType);
        Type wrapped = inner?.ModelClrType ?? typeof(object);
        if (inner is null || UsesOptional(inner))
        {
            return typeof(Optional<>).MakeGenericType(wrapped);
        }

        return MakeNullable(wrapped);
    }

    public override PropertyCacheLevel GetPropertyCacheLevel(IPublishedPropertyType propertyType) =>
        ResolveInner(propertyType)?.CacheLevel ?? PropertyCacheLevel.Element;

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
        IPublishedPropertyType? inner = ResolveInner(propertyType);
        if (inter is not OptionalityEnvelope { HasValue: true } envelope || inner is null)
        {
            // Not set, or there's no wrapped Data Type to read the value with.
            return null;
        }

        bool optional = UsesOptional(inner);
        object? value;
        try
        {
            var innerInter = inner.ConvertSourceToInter(owner, envelope.Value, preview);
            value = inner.ConvertInterToObject(owner, referenceCacheLevel, innerInter, preview);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Usually a value saved under a different wrapped Data Type (see README "Changing the wrapped
            // Data Type"). It's still set, so it's set to nothing: the empty value, or an Optional<T>
            // holding null.
            _logger.LogWarning(
                ex,
                "Couldn't convert the Optionality value of {Alias} on {Owner} with its wrapped Data Type; using no value",
                propertyType.Alias,
                owner.Key);
            value = null;
        }

        // ClrType is ModelClrType with Models Builder's placeholders replaced by the real model types.
        Type wrapped = inner.ClrType ?? inner.ModelClrType;
        if (optional && value is not null && !(Nullable.GetUnderlyingType(wrapped) ?? wrapped).IsInstanceOfType(value))
        {
            // The wrapped converter gave something that isn't its own type, so it can't go in an
            // Optional<T>: e.g. a single-item Multinode Treepicker outside a request gives its UDIs.
            // As above, it's still set, but to nothing.
            _logger.LogWarning(
                "The wrapped Data Type of the Optionality property {Alias} on {Owner} gave a {ValueType}, not a {WrappedType}; using no value",
                propertyType.Alias,
                owner.Key,
                value.GetType(),
                wrapped);
            value = null;
        }

        value ??= _emptyValues.GetEmptyValue(inner);
        return optional
            ? Activator.CreateInstance(typeof(Optional<>).MakeGenericType(wrapped), [value])
            : value;
    }

    // Content Delivery API: the same rule as for Razor, with the wrapped Data Type's Delivery API types.
    // Not set is null. When set, it's the wrapped Data Type's own Delivery API value, with null
    // replaced by its Delivery API empty value (e.g. "", [] or empty rich text). For Data Types with no
    // empty value (e.g. a single Content Picker, or a date), null would be ambiguous, so the value is
    // wrapped as { "hasValue": true, "value": … }, as Razor wraps it in an Optional<T>; so is every
    // value when Optionality:AlwaysReturnOptional is on. The value comes through the inner property
    // type, so Umbraco's choice of converter, and expansion of pickers and blocks, apply as usual.
    // An unset value's kept draft is never exposed.

    public PropertyCacheLevel GetDeliveryApiPropertyCacheLevel(IPublishedPropertyType propertyType) =>
        ResolveInner(propertyType)?.DeliveryApiCacheLevel ?? PropertyCacheLevel.Element;

    public PropertyCacheLevel GetDeliveryApiPropertyCacheLevelForExpansion(IPublishedPropertyType propertyType) =>
        ResolveInner(propertyType)?.DeliveryApiCacheLevelForExpansion ?? PropertyCacheLevel.Element;

    public Type GetDeliveryApiPropertyValueType(IPublishedPropertyType propertyType)
    {
        IPublishedPropertyType? inner = ResolveInner(propertyType);
        Type wrapped = inner?.DeliveryApiModelClrType ?? typeof(object);
        if (inner is null || UsesDeliveryApiOptional(inner))
        {
            return typeof(OptionalityDeliveryApiValue);
        }

        return MakeNullable(wrapped);
    }

    public object? ConvertIntermediateToDeliveryApiObject(
        IPublishedElement owner,
        IPublishedPropertyType propertyType,
        PropertyCacheLevel referenceCacheLevel,
        object? inter,
        bool preview,
        bool expanding)
    {
        IPublishedPropertyType? inner = ResolveInner(propertyType);
        if (inter is not OptionalityEnvelope { HasValue: true } envelope || inner is null)
        {
            // Not set, or there's no wrapped Data Type to read the value with.
            return null;
        }

        bool optional = UsesDeliveryApiOptional(inner);
        object? value;
        try
        {
            var innerInter = inner.ConvertSourceToInter(owner, envelope.Value, preview);
            value = inner.ConvertInterToDeliveryApiObject(owner, referenceCacheLevel, innerInter, preview, expanding);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // As for Razor: still set, but to nothing.
            _logger.LogWarning(
                ex,
                "Couldn't convert the Optionality value of {Alias} on {Owner} with its wrapped Data Type for the Delivery API; using no value",
                propertyType.Alias,
                owner.Key);
            value = null;
        }

        value ??= _emptyValues.GetDeliveryApiEmptyValue(inner);
        return optional ? new OptionalityDeliveryApiValue(true, value) : value;
    }

    /// <summary>The wrapped Data Type's published property type for this property, or null when there's no wrapped Data Type.</summary>
    private IPublishedPropertyType? ResolveInner(IPublishedPropertyType propertyType) =>
        _innerCache.GetValue(propertyType, p => new InnerResolution(ResolveInnerUncached(p))).Inner;

    private IPublishedPropertyType? ResolveInnerUncached(IPublishedPropertyType propertyType)
    {
        if (propertyType.ContentType is null ||
            propertyType.DataType.ConfigurationObject is not OptionalityConfiguration config ||
            config.InnerDataTypeKey is not Guid key)
        {
            return null;
        }

        var dataType = _dataTypeService.GetAsync(key).GetAwaiter().GetResult();
        return dataType is null
            ? null
            : _contentTypeFactory.CreatePropertyType(propertyType.ContentType, propertyType.Alias, dataType.Id, propertyType.Variations);
    }

    /// <summary>Whether a property wrapping <paramref name="wrapped"/> returns <see cref="Optional{T}"/>, rather than its type made nullable.</summary>
    private bool UsesOptional(IPublishedPropertyType wrapped) => _alwaysReturnOptional || !_emptyValues.HasEmptyValue(wrapped);

    private bool UsesDeliveryApiOptional(IPublishedPropertyType wrapped) => _alwaysReturnOptional || !_emptyValues.HasDeliveryApiEmptyValue(wrapped);

    private static Type MakeNullable(Type type) =>
        type.IsValueType && Nullable.GetUnderlyingType(type) is null ? typeof(Nullable<>).MakeGenericType(type) : type;

    // A class, as ConditionalWeakTable needs one, and null (no wrapped Data Type) is cached too.
    private sealed record InnerResolution(IPublishedPropertyType? Inner);

    /// <summary>A stored value: whether it's set, and the wrapped editor's value in its stored form.</summary>
    private sealed record OptionalityEnvelope(bool HasValue, object? Value);
}

/// <summary>
/// An Optionality property's value in the Content Delivery API, when it's set and its wrapped type
/// has no empty value (or <c>Optionality:AlwaysReturnOptional</c> is on). Not set is <c>null</c>.
/// </summary>
/// <param name="HasValue">Always true: a property that isn't set is <c>null</c>.</param>
/// <param name="Value">The wrapped Data Type's Delivery API value, which may be <c>null</c> (set to nothing).</param>
public record OptionalityDeliveryApiValue(bool HasValue, object? Value);
