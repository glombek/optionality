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

    // The interfaces an array implements, and List<T>: an empty one can't be mistaken for a real value,
    // and has no other state to fill in.
    private static readonly HashSet<Type> CollectionsWithAnEmptyValue =
    [
        typeof(IEnumerable<>),
        typeof(ICollection<>),
        typeof(IList<>),
        typeof(IReadOnlyCollection<>),
        typeof(IReadOnlyList<>),
        typeof(List<>),
    ];

    public bool HasEmptyValue(IPublishedPropertyType wrapped) =>
        overrides.HasEmptyValue(wrapped, wrapped.ModelClrType)
        ?? _hasEmpty.GetValue(wrapped, w => new StrongBox<bool>(HasEmpty(w))).Value;

    public bool HasDeliveryApiEmptyValue(IPublishedPropertyType wrapped) =>
        overrides.HasEmptyValue(wrapped, wrapped.DeliveryApiModelClrType)
        ?? _hasDeliveryApiEmpty.GetValue(wrapped, w => new StrongBox<bool>(GetDeliveryApiEmpty(w) is not null)).Value;

    /// <summary>The empty value, or <c>null</c> when there isn't one.</summary>
    public object? GetEmptyValue(IPublishedPropertyType wrapped)
    {
        // ClrType is ModelClrType with Models Builder's placeholders replaced by the real model types.
        Type type = wrapped.ClrType ?? wrapped.ModelClrType;
        return overrides.HasEmptyValue(wrapped, wrapped.ModelClrType) switch
        {
            true => overrides.GetEmptyValue(wrapped, type, wrapped.ModelClrType),
            false => null,
            null => Convert(wrapped, deliveryApi: false, () => EmptyFor(type)),
        };
    }

    /// <summary>The empty value for the Delivery API, or <c>null</c> when there isn't one.</summary>
    public object? GetDeliveryApiEmptyValue(IPublishedPropertyType wrapped) =>
        overrides.HasEmptyValue(wrapped, wrapped.DeliveryApiModelClrType) switch
        {
            true => overrides.GetEmptyValue(wrapped, wrapped.DeliveryApiModelClrType),
            false => null,
            null => GetDeliveryApiEmpty(wrapped),
        };

    // Decided by ModelClrType, as ClrType throws until a Models Builder model has been compiled, and
    // this decides the type the model is generated with.
    private bool HasEmpty(IPublishedPropertyType wrapped) =>
        Convert(wrapped, deliveryApi: false, () => TypeHasEmpty(wrapped.ModelClrType) ? true : null) is not null;

    private object? GetDeliveryApiEmpty(IPublishedPropertyType wrapped) =>
        Convert(wrapped, deliveryApi: true, () => EmptyFor(wrapped.DeliveryApiModelClrType));

    /// <summary>What the wrapped Data Type's converter gives for no value, or <paramref name="ifNull"/>'s result when that's null.</summary>
    private object? Convert(IPublishedPropertyType wrapped, bool deliveryApi, Func<object?> ifNull)
    {
        var owner = new NoValueElement(wrapped.ContentType);
        try
        {
            object? inter = wrapped.ConvertSourceToInter(owner, null, false);
            return (deliveryApi
                ? wrapped.ConvertInterToDeliveryApiObject(owner, PropertyCacheLevel.Element, inter, false, false)
                : wrapped.ConvertInterToObject(owner, PropertyCacheLevel.Element, inter, false)) ?? ifNull();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A converter that can't convert no value outside a real page has no empty value we can use.
            logger.LogDebug(ex, "The {EditorAlias} converter couldn't convert no value, so it has no empty value", wrapped.EditorAlias);
            return null;
        }
    }

    /// <summary>
    /// Whether a type whose converter gives null for no value has an empty value. Looks only at the
    /// type's shape, as its arguments can be Models Builder's placeholders.
    /// </summary>
    private static bool TypeHasEmpty(Type type) => type switch
    {
        // Umbraco reads null as default(T) for a value type, so that's what a plain property gives.
        { IsValueType: true } => Nullable.GetUnderlyingType(type) is null,

        // Not IsSZArray, which Models Builder's placeholder arrays don't implement.
        { IsArray: true } => type.GetArrayRank() == 1,
        { IsGenericType: true } => CollectionsWithAnEmptyValue.Contains(type.GetGenericTypeDefinition()),
        _ => false,
    };

    /// <summary>The empty value for a type whose converter gives null for no value, or null if it has none.</summary>
    private static object? EmptyFor(Type type) => type switch
    {
        _ when !TypeHasEmpty(type) => null,
        { IsArray: true } => Array.CreateInstance(type.GetElementType()!, 0),
        { IsInterface: true } => Array.CreateInstance(type.GetGenericArguments()[0], 0),
        _ => Activator.CreateInstance(type),
    };
}
