using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Editors;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.Validation;
using Umbraco.Cms.Core.PropertyEditors.Validators;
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
        Validators.Add(new WrappedEditorValidator(this));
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
        JsonObject? envelope = ToJsonObject(editorValue.Value);
        if (envelope is null)
        {
            return null;
        }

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
            return EditorValue(hasValue, FromJsonNode(ToJsonObject(stored)?[ValueKey]));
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

    // Validation: DataValueEditor.Validate isn't virtual, so Optionality plugs in through its
    // validators. All of them check the inner value, and only when "Has value" is on: an unset value
    // is always valid (that's what Optionality is for), and a kept draft value isn't checked.

    /// <summary>The property's Mandatory setting, applied to the inner value.</summary>
    public override IValueRequiredValidator RequiredValidator => new InnerRequiredValidator(this);

    /// <summary>The property's regex setting, applied to the inner value.</summary>
    public override IValueFormatValidator FormatValidator => new InnerFormatValidator(this);

    /// <summary>The editor value when "Has value" is on, as the wrapped editor receives it; otherwise nothing to validate.</summary>
    private static bool TryGetSetValue(object? value, out object? innerValue)
    {
        JsonObject? envelope = ToJsonObject(value);
        innerValue = envelope is not null ? FromJsonNode(envelope[ValueKey]) : null;
        return envelope?[HasValueKey]?.GetValueKind() == JsonValueKind.True;
    }

    private static (string? Text, string ValueType) AsText(object? innerValue) => innerValue switch
    {
        JsonNode node => (node.ToJsonString(), ValueTypes.Json),
        null => (null, ValueTypes.String),
        _ => (Convert.ToString(innerValue, CultureInfo.InvariantCulture), ValueTypes.String),
    };

    /// <summary>The wrapped Data Type's value editor, when it's one that can have its own Mandatory and
    /// regex validation (e.g. a Rich Text editor's Mandatory ignores empty markup).</summary>
    private DataValueEditor? InnerDataValueEditor(object? configuration) => InnerFor(configuration)?.Editor as DataValueEditor;

    /// <summary>
    /// Moves validation results with JSON paths (e.g. a wrapped Block List's, pointing at a block)
    /// under <c>value</c>, as the wrapped editor's value is the envelope's <c>value</c> in the editor.
    /// </summary>
    internal static IEnumerable<ValidationResult> UnderValue(IEnumerable<ValidationResult> results) =>
        results.Select(result =>
        {
            if (result is not INestedValidationResults)
            {
                return result;
            }

            var atValue = new NestedJsonPathValidationResults(ValueKey);
            atValue.ValidationResults.Add(result);
            var wrapped = new NestedValidationResults();
            wrapped.ValidationResults.Add(atValue);
            return (ValidationResult)wrapped;
        });

    private sealed class InnerRequiredValidator(OptionalityDataValueEditor owner) : IValueRequiredValidator
    {
        public IEnumerable<ValidationResult> ValidateRequired(object? value, string? valueType)
        {
            if (!TryGetSetValue(value, out object? innerValue))
            {
                return [];
            }

            if (owner.InnerDataValueEditor(null) is { } inner)
            {
                return UnderValue(inner.RequiredValidator.ValidateRequired(innerValue, inner.ValueType));
            }

            // No wrapped editor to ask, so use Umbraco's own rules for the value's shape.
            (string? text, string innerValueType) = AsText(innerValue);
            return new RequiredValidator().ValidateRequired(text, innerValueType);
        }
    }

    private sealed class InnerFormatValidator(OptionalityDataValueEditor owner) : IValueFormatValidator
    {
        public IEnumerable<ValidationResult> ValidateFormat(object? value, string? valueType, string format)
        {
            // Like Umbraco, an empty value isn't checked against the regex: that's Mandatory's job.
            if (!TryGetSetValue(value, out object? innerValue) || string.IsNullOrWhiteSpace(AsText(innerValue).Text))
            {
                return [];
            }

            return owner.InnerDataValueEditor(null) is { } inner
                ? UnderValue(inner.FormatValidator.ValidateFormat(innerValue, inner.ValueType, format))
                : new RegexValidator().ValidateFormat(AsText(innerValue).Text, ValueTypes.String, format);
        }
    }

    /// <summary>The wrapped Data Type's own validation, e.g. a Numeric's min/max or an Email's format.</summary>
    private sealed class WrappedEditorValidator(OptionalityDataValueEditor owner) : IValueValidator
    {
        public IEnumerable<ValidationResult> Validate(object? value, string? valueType, object? dataTypeConfiguration, PropertyValidationContext validationContext) =>
            TryGetSetValue(value, out object? innerValue) && owner.InnerFor(dataTypeConfiguration) is { } inner
                ? UnderValue(inner.Editor.Validate(innerValue, false, null, validationContext))
                : [];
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
    internal static (bool HasValue, object? Value) ReadStored(object? stored)
    {
        JsonObject? envelope = ToJsonObject(stored);
        if (envelope is null)
        {
            return (false, null);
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

    /// <summary>The wrapped Data Type recorded in a stored envelope, if any.</summary>
    internal static Guid? ReadDataTypeKey(object? stored) =>
        ToJsonObject(stored)?[DataTypeKey] is JsonValue key && key.TryGetValue(out string? text) && Guid.TryParse(text, out Guid guid)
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
