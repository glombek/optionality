using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Editors;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Extensions;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// Hands the <c>value</c> part of the stored <c>{ "hasValue": bool, "value": … }</c> envelope to the
/// wrapped Data Type's own value editor, so it gets the same conversion to and from the editor
/// (e.g. a Content Picker's key ↔ UDI), reference tracking and tags as it would unwrapped.
/// </summary>
/// <remarks>
/// <para>When "Has value" is off, the inner value is kept (so turning it back on restores it) but treated
/// as a hidden draft: it reports no references or tags, so it doesn't show in "Used by" or block deletes.</para>
/// <para>Umbraco asks a value editor for references with only the stored value to go on — no Data Type
/// or configuration — so saved envelopes also record the wrapped Data Type's key
/// (<c>"dataType"</c>), the way block editors record each block's content type. Values saved before
/// that (or written directly) report no references until they're saved again.</para>
/// </remarks>
public class OptionalityDataValueEditor : DataValueEditor, IDataValueReference, IDataValueTags
{
    /// <summary>Umbraco's serializer, which converts an <see cref="object"/> value the way the Management
    /// API does. A fixed instance, so envelopes can be read without an editor (see <see cref="ReadStored"/>)
    /// and the stored format doesn't depend on how a site configures its own serializer.</summary>
    private static readonly IJsonSerializer Json = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());

    private readonly IDataTypeService _dataTypeService;
    private readonly IShortStringHelper _shortStringHelper;

    private readonly Dictionary<Guid, (IDataType DataType, IDataValueEditor Editor)?> _inner = [];

    public OptionalityDataValueEditor(
        IShortStringHelper shortStringHelper,
        IJsonSerializer jsonSerializer,
        IIOHelper ioHelper,
        DataEditorAttribute attribute,
        IDataTypeService dataTypeService)
        : base(shortStringHelper, jsonSerializer, ioHelper, attribute)
    {
        _dataTypeService = dataTypeService;
        _shortStringHelper = shortStringHelper;
    }

    /// <summary>The stored envelope, and the editor's (which never sends <see cref="DataType"/>).
    /// Read with <see cref="Json"/>, <c>Envelope&lt;object&gt;.Value</c> is just what the wrapped editor
    /// would have been sent unwrapped.</summary>
    private sealed record Envelope<TValue>(bool HasValue, TValue? Value, Guid? DataType = null);

    public override object? FromEditor(ContentPropertyData editorValue, object? currentValue)
    {
        if (InnerFor(editorValue.DataTypeConfiguration) is not { } inner)
        {
            // No wrapped editor to ask, so store what the editor sent.
            return base.FromEditor(editorValue, currentValue);
        }

        if (Read<object>(editorValue.Value) is not { } envelope)
        {
            return null;
        }

        var innerEditorValue = new ContentPropertyData(envelope.Value, inner.DataType.ConfigurationObject)
        {
            ContentKey = editorValue.ContentKey,
            PropertyTypeKey = editorValue.PropertyTypeKey,
        };
        object? stored = inner.Editor.FromEditor(innerEditorValue, ReadStored(currentValue).Value);

        return Json.Serialize(envelope with { Value = AsJson(stored, inner.Editor), DataType = inner.DataType.Key });
    }

    public override object? ToEditor(IProperty property, string? culture = null, string? segment = null)
    {
        IDataType? outer = _dataTypeService.GetAsync(property.PropertyType.DataTypeKey).GetAwaiter().GetResult();
        if (InnerFor(outer?.ConfigurationObject) is not { } inner)
        {
            // No wrapped editor to ask, so send what's stored, or an empty envelope if nothing is
            // (the base editor would send an empty string, which the editor can't read as one).
            return base.ToEditor(property, culture, segment) switch
            {
                null or "" => EmptyEditorValue(),
                var value => value,
            };
        }

        // The inner editor reads its value from a property, so give it one holding just the inner value.
        (bool hasValue, object? storedInner) = ReadStored(property.GetValue(culture, segment));
        var innerProperty = new Property(new PropertyType(_shortStringHelper, inner.DataType, property.Alias)
        {
            Variations = property.PropertyType.Variations,
        });
        innerProperty.SetValue(storedInner, culture, segment);

        return new Dictionary<string, object?>
        {
            ["hasValue"] = hasValue,
            ["value"] = inner.Editor.ToEditor(innerProperty, culture, segment),
        };
    }

    private static Dictionary<string, object?> EmptyEditorValue() => new()
    {
        ["hasValue"] = false,
        ["value"] = null,
    };

    /// <summary>The element types the wrapped editor is configured with (for a wrapped Block List or
    /// Block Grid), so Umbraco knows they're in use.</summary>
    public override IEnumerable<Guid> ConfiguredElementTypeKeys() =>
        InnerFor(null)?.Editor.ConfiguredElementTypeKeys() ?? [];

    public IEnumerable<UmbracoEntityReference> GetReferences(object? value)
    {
        (bool hasValue, object? storedInner) = ReadStored(value);
        Guid? innerDataTypeKey = Read<JsonNode>(value)?.DataType ?? (ConfigurationObject as OptionalityConfiguration)?.InnerDataTypeKey;
        return hasValue && Inner(innerDataTypeKey)?.Editor is IDataValueReference references
            ? references.GetReferences(storedInner)
            : [];
    }

    /// <summary>Relation types the wrapped editor adds automatically, when the configuration is known.
    /// Umbraco combines these across every editor, and the built-in pickers already report theirs, so
    /// an empty list here (no configuration) doesn't stop wrapped pickers' relations being refreshed.</summary>
    public IEnumerable<string> GetAutomaticRelationTypesAliases() =>
        InnerFor(null)?.Editor is IDataValueReference references ? references.GetAutomaticRelationTypesAliases() : [];

    public IEnumerable<ITag> GetTags(object? value, object? dataTypeConfiguration, int? languageId)
    {
        (bool hasValue, object? storedInner) = ReadStored(value);
        return hasValue && InnerFor(dataTypeConfiguration) is { Editor: IDataValueTags tags } inner
            ? tags.GetTags(storedInner, inner.DataType.ConfigurationObject, languageId)
            : [];
    }

    /// <summary>A wrapped Data Type and its value editor, or null if it's not set or has been deleted.</summary>
    private (IDataType DataType, IDataValueEditor Editor)? Inner(Guid? innerDataTypeKey)
    {
        if (innerDataTypeKey is not Guid key)
        {
            return null;
        }

        if (!_inner.TryGetValue(key, out var inner))
        {
            IDataType? dataType = _dataTypeService.GetAsync(key).GetAwaiter().GetResult();
            inner = dataType?.Editor is { } editor ? (dataType, editor.GetValueEditor(dataType.ConfigurationObject)) : null;
            _inner[key] = inner;
        }

        return inner;
    }

    /// <summary>The wrapped Data Type from an Optionality Data Type's configuration. Umbraco doesn't
    /// always set <see cref="DataValueEditor.ConfigurationObject"/>, so callers pass what they have.</summary>
    private (IDataType DataType, IDataValueEditor Editor)? InnerFor(object? configuration) =>
        Inner((configuration ?? ConfigurationObject) is OptionalityConfiguration config ? config.InnerDataTypeKey : null);

    /// <summary>An envelope from stored JSON text or the editor's JSON, or null if it isn't one.</summary>
    private static Envelope<TValue>? Read<TValue>(object? value)
    {
        try
        {
            return value is not null && Json.TryDeserialize(value, out Envelope<TValue>? envelope) ? envelope : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The stored inner value as the wrapped editor would read it from the database: JSON
    /// text for objects and arrays, otherwise a scalar.</summary>
    internal static (bool HasValue, object? Value) ReadStored(object? stored) =>
        Read<JsonNode>(stored) is { } envelope
            ? (envelope.HasValue, envelope.Value is JsonValue scalar ? ReadScalar(scalar) : envelope.Value?.ToJsonString())
            : (false, null);

    /// <summary>A stored scalar. Numbers are read as precisely as they were stored (int, long, then
    /// decimal, so a decimal with more than 15 significant digits isn't rounded through a double), and
    /// only as a double when they don't fit a decimal.</summary>
    private static object? ReadScalar(JsonValue scalar)
    {
        if (scalar.GetValueKind() == JsonValueKind.Number)
        {
            if (scalar.TryGetValue(out int intValue))
            {
                return intValue;
            }

            if (scalar.TryGetValue(out long longValue))
            {
                return longValue;
            }

            if (scalar.TryGetValue(out decimal decimalValue))
            {
                return decimalValue;
            }

            if (scalar.TryGetValue(out double doubleValue))
            {
                return doubleValue;
            }
        }

        return Json.Deserialize<object>(scalar.ToJsonString());
    }

    /// <summary>JSON-valued editors store JSON text; keeping it as JSON in the envelope (rather than a
    /// string of JSON) keeps the stored value readable and is what <see cref="OptionalityValueConverter"/> expects.</summary>
    private static object? AsJson(object? stored, IDataValueEditor editor)
    {
        if (stored is string text && editor.ValueType.InvariantEquals(ValueTypes.Json) && text.DetectIsJson())
        {
            try
            {
                return JsonNode.Parse(text);
            }
            catch (JsonException)
            {
                // Not JSON after all, so keep it as text.
            }
        }

        return stored;
    }
}
