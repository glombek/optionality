using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Editors;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;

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
    private const string HasValueKey = "hasValue";
    private const string ValueKey = "value";
    private const string DataTypeKey = "dataType";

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

    public override object? FromEditor(ContentPropertyData editorValue, object? currentValue)
    {
        if (editorValue.Value is null)
        {
            return null;
        }

        // Callers that don't know about Optionality (e.g. an import, or the API with a plain value)
        // send the wrapped editor's value on its own: treat it as set, as for values saved before the switch.
        JsonObject envelope = TryGetEnvelope(editorValue.Value) ?? new JsonObject
        {
            [HasValueKey] = IsSet(editorValue.Value),
            [ValueKey] = ToNode(editorValue.Value),
        };

        bool hasValue = envelope[HasValueKey]?.GetValueKind() == JsonValueKind.True;
        object? editorInner = FromJsonNode(envelope[ValueKey]);

        if (InnerFor(editorValue.DataTypeConfiguration) is not { } inner)
        {
            // No wrapped editor to ask, so store what the editor sent.
            return Serialize(hasValue, envelope[ValueKey]?.DeepClone(), null);
        }

        var innerEditorValue = new ContentPropertyData(editorInner, inner.DataType.ConfigurationObject)
        {
            ContentKey = editorValue.ContentKey,
            PropertyTypeKey = editorValue.PropertyTypeKey,
        };
        object? currentInner = ReadStored(currentValue).Value;
        object? stored = inner.Editor.FromEditor(innerEditorValue, currentInner);

        return Serialize(hasValue, ToStoredNode(stored, inner.Editor.ValueType), inner.DataType.Key);
    }

    public override object? ToEditor(IProperty property, string? culture = null, string? segment = null)
    {
        object? stored = property.GetValue(culture, segment);
        (bool hasValue, object? storedInner) = ReadStored(stored);
        IDataType? outer = _dataTypeService.GetAsync(property.PropertyType.DataTypeKey).GetAwaiter().GetResult();
        if (InnerFor(outer?.ConfigurationObject) is not { } inner)
        {
            // No wrapped editor to ask, so send what's stored in the shape it was saved in: objects
            // and arrays as JSON, not as a string of JSON, so saving it back doesn't change its shape.
            // A value saved before switching to Optionality isn't an envelope, so it's sent as it is,
            // apart from JSON text for an object or array, which is sent as JSON for the same reason.
            return EditorValue(hasValue, TryGetEnvelope(stored) is { } envelope ? FromJsonNode(envelope[ValueKey]) : ParseJsonContainer(storedInner));
        }

        // The inner editor reads its value from a property, so give it one holding just the inner value.
        var innerPropertyType = new PropertyType(_shortStringHelper, inner.DataType, property.Alias)
        {
            Variations = property.PropertyType.Variations,
        };
        var innerProperty = new Property(innerPropertyType);
        innerProperty.SetValue(storedInner, culture, segment);

        return EditorValue(hasValue, inner.Editor.ToEditor(innerProperty, culture, segment));
    }

    /// <summary>The element types the wrapped editor is configured with (for a wrapped Block List or
    /// Block Grid), so Umbraco knows they're in use.</summary>
    public override IEnumerable<Guid> ConfiguredElementTypeKeys() =>
        InnerFor(null)?.Editor.ConfiguredElementTypeKeys() ?? [];

    public IEnumerable<UmbracoEntityReference> GetReferences(object? value)
    {
        (bool hasValue, object? storedInner) = ReadStored(value);
        return hasValue && Inner(ReadDataTypeKey(value) ?? (ConfigurationObject as OptionalityConfiguration)?.InnerDataTypeKey)?.Editor is IDataValueReference references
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

    /// <summary>Reads a stored envelope, returning the inner value in the form the wrapped editor stores
    /// it in: text for JSON-valued editors (as they'd read it from the database), otherwise a scalar.</summary>
    /// <remarks>
    /// A stored value that isn't an envelope was saved before the property was switched to Optionality.
    /// It's read as set (unless it's empty) with the value as it is, so switching doesn't lose content.
    /// </remarks>
    internal static (bool HasValue, object? Value) ReadStored(object? stored)
    {
        if (TryGetEnvelope(stored) is not { } envelope)
        {
            return (IsSet(stored), stored);
        }

        bool hasValue = envelope[HasValueKey]?.GetValueKind() == JsonValueKind.True;
        JsonNode? value = envelope[ValueKey];
        return (hasValue, value switch
        {
            null => null,
            JsonObject or JsonArray => value.ToJsonString(),
            _ => FromJsonNode(value),
        });
    }

    /// <summary>JSON-valued editors store JSON text; keeping it as JSON in the envelope (rather than a
    /// string of JSON) keeps the stored value readable and is what <see cref="OptionalityValueConverter"/> expects.</summary>
    internal static JsonNode? ToStoredNode(object? stored, string? valueType)
    {
        if (stored is string text && valueType == ValueTypes.Json && LooksLikeJson(text))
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

        return stored switch
        {
            null => null,
            JsonNode node => node.DeepClone(),
            _ => JsonSerializer.SerializeToNode(stored),
        };
    }

    private static bool LooksLikeJson(string text)
    {
        string trimmed = text.TrimStart();
        return trimmed.StartsWith('{') || trimmed.StartsWith('[');
    }

    private static string Serialize(bool hasValue, JsonNode? value, Guid? innerDataTypeKey)
    {
        var envelope = new JsonObject { [HasValueKey] = hasValue, [ValueKey] = value };
        if (innerDataTypeKey is Guid key)
        {
            envelope[DataTypeKey] = key;
        }

        return envelope.ToJsonString();
    }

    /// <summary>The value as an Optionality envelope, or null if it isn't one (no boolean <c>hasValue</c>).</summary>
    private static JsonObject? TryGetEnvelope(object? value) =>
        ToJsonObject(value) is { } obj && obj[HasValueKey]?.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? obj : null;

    /// <summary>Whether a value saved without Optionality counts as set: anything but null or empty text.</summary>
    private static bool IsSet(object? value) => value switch
    {
        null => false,
        string text => !string.IsNullOrWhiteSpace(text),
        JsonValue json when json.GetValueKind() == JsonValueKind.String => !string.IsNullOrWhiteSpace(json.GetValue<string>()),
        JsonValue json => json.GetValueKind() != JsonValueKind.Null,
        _ => true,
    };

    /// <summary>JSON text for an object or array as JSON; anything else as it is.</summary>
    private static object? ParseJsonContainer(object? value)
    {
        if (value is not string text || text.TrimStart() is not ['{' or '[', ..])
        {
            return value;
        }

        try
        {
            JsonNode? node = JsonNode.Parse(text);
            return node is JsonObject or JsonArray ? node : value;
        }
        catch (JsonException)
        {
            return value;
        }
    }

    private static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        JsonNode node => node.DeepClone(),
        JsonElement element => JsonNode.Parse(element.GetRawText()),
        _ => JsonSerializer.SerializeToNode(value),
    };

    /// <summary>The wrapped Data Type recorded in a stored envelope, if any.</summary>
    internal static Guid? ReadDataTypeKey(object? stored) =>
        TryGetEnvelope(stored)?[DataTypeKey] is JsonValue key && key.TryGetValue(out string? text) && Guid.TryParse(text, out Guid guid)
            ? guid
            : null;

    private static Dictionary<string, object?> EditorValue(bool hasValue, object? value) =>
        new() { [HasValueKey] = hasValue, [ValueKey] = value };

    /// <summary>The envelope as JSON, whether it arrives as stored text or as whatever shape the
    /// Management API deserialized the editor's value into.</summary>
    private static JsonObject? ToJsonObject(object? value)
    {
        try
        {
            JsonNode? node = value switch
            {
                null => null,
                JsonObject obj => obj,
                JsonNode other => other,
                string text when !string.IsNullOrWhiteSpace(text) => JsonNode.Parse(text),
                string => null,
                JsonElement element => JsonNode.Parse(element.GetRawText()),
                _ => JsonSerializer.SerializeToNode(value),
            };
            return node as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Gives the wrapped editor its value in the shapes it gets from the Management API:
    /// scalars as .NET values, objects and arrays as JSON nodes.</summary>
    private static object? FromJsonNode(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        if (node is JsonObject or JsonArray)
        {
            return node.DeepClone();
        }

        JsonValue value = node.AsValue();
        return value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => FromJsonNumber(value.ToJsonString()),
            _ => null,
        };
    }

    /// <summary>Whole numbers as long, others as decimal, or double when they're outside decimal's range
    /// (e.g. 1e30). Parsed from the text, as a JsonValue made from an int won't give itself up as a long.</summary>
    private static object FromJsonNumber(string text)
    {
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long whole))
        {
            return whole;
        }

        if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal fraction))
        {
            return fraction;
        }

        return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
