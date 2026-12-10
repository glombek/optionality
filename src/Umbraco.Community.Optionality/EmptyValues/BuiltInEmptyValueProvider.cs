using Umbraco.Cms.Core.Models.Blocks;
using Umbraco.Cms.Core.Models.DeliveryApi;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>
/// Empty values for the types where one can't be mistaken for a real value: booleans, numbers and
/// enums (their default), text, collections, block lists and grids, and rich text. Anything else,
/// such as a single picked item, a link, an image crop or a date, has no empty value.
/// </summary>
public class BuiltInEmptyValueProvider : IOptionalityEmptyValueProvider
{
    private static readonly HashSet<Type> DefaultValueTypes =
    [
        typeof(bool),
        typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
        typeof(int), typeof(uint), typeof(long), typeof(ulong),
        typeof(float), typeof(double), typeof(decimal),
    ];

    // The collection interfaces an empty array is.
    private static readonly HashSet<Type> CollectionInterfaces =
    [
        typeof(IEnumerable<>),
        typeof(IReadOnlyCollection<>),
        typeof(IReadOnlyList<>),
        typeof(ICollection<>),
        typeof(IList<>),
    ];

    public bool HasEmptyValue(Type type) =>
        DefaultValueTypes.Contains(type)
        || type.IsEnum
        || type == typeof(string)
        || type.IsArray
        || IsCollectionInterface(type)
        || type == typeof(BlockListModel)
        || type == typeof(BlockGridModel)
        || type == typeof(IHtmlEncodedString)
        || type == typeof(RichTextModel)
        || type == typeof(ApiBlockListModel)
        || type == typeof(ApiBlockGridModel);

    public object GetEmptyValue(Type type) => type switch
    {
        _ when DefaultValueTypes.Contains(type) || type.IsEnum => Activator.CreateInstance(type)!,
        _ when type == typeof(string) => string.Empty,
        _ when type.IsArray => Array.CreateInstance(type.GetElementType()!, 0),
        _ when IsCollectionInterface(type) => Array.CreateInstance(type.GetGenericArguments()[0], 0),
        _ when type == typeof(BlockListModel) => BlockListModel.Empty,
        _ when type == typeof(BlockGridModel) => BlockGridModel.Empty,
        _ when type == typeof(IHtmlEncodedString) => new HtmlEncodedString(string.Empty),
        _ when type == typeof(RichTextModel) => RichTextModel.Empty(),
        _ when type == typeof(ApiBlockListModel) => new ApiBlockListModel([]),
        // 12 is Umbraco's default number of grid columns.
        _ when type == typeof(ApiBlockGridModel) => new ApiBlockGridModel(12, []),
        _ => throw new ArgumentException($"{type} has no empty value.", nameof(type)),
    };

    private static bool IsCollectionInterface(Type type) =>
        type.IsGenericType && CollectionInterfaces.Contains(type.GetGenericTypeDefinition());
}
