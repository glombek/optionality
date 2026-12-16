using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;

namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>
/// The empty value ("set to nothing") of a wrapped Data Type: what its own converter gives for a
/// property with no value, such as <c>0</c>, <c>""</c> or an empty list, unless a provider overrides
/// it. A Data Type whose converter gives <c>null</c> has no empty value, so <c>null</c> couldn't tell
/// "not set" from "set to nothing", and the property is an <c>Optional&lt;T&gt;</c>.
/// </summary>
public class EditorEmptyValues(OptionalityEmptyValueProviderCollection overrides, ILogger<EditorEmptyValues> logger)
{
    // Whether each wrapped property type has an empty value, for Razor and for the Delivery API. The
    // values themselves aren't kept, so a converter's fresh empty list is never shared.
    private readonly ConditionalWeakTable<IPublishedPropertyType, StrongBox<bool>> _hasEmpty = new();
    private readonly ConditionalWeakTable<IPublishedPropertyType, StrongBox<bool>> _hasDeliveryApiEmpty = new();

    public bool HasEmptyValue(IPublishedPropertyType wrapped) =>
        overrides.HasEmptyValue(wrapped, wrapped.ModelClrType)
        ?? _hasEmpty.GetValue(wrapped, w => new StrongBox<bool>(Convert(w, deliveryApi: false) is not null)).Value;

    public bool HasDeliveryApiEmptyValue(IPublishedPropertyType wrapped) =>
        overrides.HasEmptyValue(wrapped, wrapped.DeliveryApiModelClrType)
        ?? _hasDeliveryApiEmpty.GetValue(wrapped, w => new StrongBox<bool>(Convert(w, deliveryApi: true) is not null)).Value;

    /// <summary>The empty value, or <c>null</c> when there isn't one.</summary>
    public object? GetEmptyValue(IPublishedPropertyType wrapped)
    {
        // ClrType is ModelClrType with Models Builder's placeholders replaced by the real model types.
        Type type = wrapped.ClrType ?? wrapped.ModelClrType;
        return overrides.HasEmptyValue(wrapped, wrapped.ModelClrType) switch
        {
            true => overrides.GetEmptyValue(wrapped, type, wrapped.ModelClrType),
            false => null,
            null => Convert(wrapped, deliveryApi: false),
        };
    }

    /// <summary>The empty value for the Delivery API, or <c>null</c> when there isn't one.</summary>
    public object? GetDeliveryApiEmptyValue(IPublishedPropertyType wrapped) =>
        overrides.HasEmptyValue(wrapped, wrapped.DeliveryApiModelClrType) switch
        {
            true => overrides.GetEmptyValue(wrapped, wrapped.DeliveryApiModelClrType),
            false => null,
            null => Convert(wrapped, deliveryApi: true),
        };

    /// <summary>What the wrapped Data Type's converter gives for no value.</summary>
    private object? Convert(IPublishedPropertyType wrapped, bool deliveryApi)
    {
        var owner = new NoValueElement(wrapped.ContentType);
        try
        {
            object? inter = wrapped.ConvertSourceToInter(owner, null, false);
            object? value = deliveryApi
                ? wrapped.ConvertInterToDeliveryApiObject(owner, PropertyCacheLevel.Element, inter, false, false)
                : wrapped.ConvertInterToObject(owner, PropertyCacheLevel.Element, inter, false);

            // ClrType is ModelClrType with Models Builder's placeholders replaced by the real model types.
            return value ?? EmptyFor(deliveryApi ? wrapped.DeliveryApiModelClrType : wrapped.ClrType ?? wrapped.ModelClrType);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A converter that can't convert no value outside a real page has no empty value we can use.
            logger.LogDebug(ex, "The {EditorAlias} converter couldn't convert no value, so it has no empty value", wrapped.EditorAlias);
            return null;
        }
    }

    /// <summary>The empty value for a type whose converter gives null for no value, or null if it has none.</summary>
    private static object? EmptyFor(Type type) => type switch
    {
        // Umbraco reads null as default(T) for a value type, so that's what a plain property gives.
        { IsValueType: true } when Nullable.GetUnderlyingType(type) is null => Activator.CreateInstance(type),

        // An empty list can't be mistaken for a real one. Only collections that can be made empty with
        // no other state: arrays, the interfaces an array implements, and List<T>.
        { IsSZArray: true } => Array.CreateInstance(type.GetElementType()!, 0),
        { IsGenericType: true } when type.GetGenericTypeDefinition() == typeof(List<>) => Activator.CreateInstance(type),
        { IsInterface: true, IsGenericType: true } when type.GetGenericArguments() is [Type item] && type.IsAssignableFrom(item.MakeArrayType())
            => Array.CreateInstance(item, 0),
        _ => null,
    };
}
