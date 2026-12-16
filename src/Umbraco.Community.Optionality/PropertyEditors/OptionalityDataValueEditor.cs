using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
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
/// <para>A value saved before the property was switched to Optionality isn't an envelope. It's read as
/// set (unless it's empty) with the value as it is, so switching doesn't lose content.</para>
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
        Validators.Add(new WrappedEditorValidator(this));
    }

    /// <summary>The stored envelope, and the editor's (which never sends <see cref="DataType"/>).
    /// Read with <see cref="Json"/>, <c>Envelope&lt;object&gt;.Value</c> is just what the wrapped editor
    /// would have been sent unwrapped. Without a boolean <c>hasValue</c> it isn't an envelope.</summary>
    private sealed record Envelope<TValue>(
        [property: JsonRequired] bool HasValue,
        TValue? Value,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? DataType = null);

    public override object? FromEditor(ContentPropertyData editorValue, object? currentValue)
    {
        if (editorValue.Value is null)
        {
            return null;
        }

        Envelope<object> envelope = ReadEditorValue(editorValue.Value);
        if (InnerFor(editorValue.DataTypeConfiguration) is not { } inner)
        {
            // No wrapped editor to ask, so store what the editor sent.
            return Json.Serialize(envelope);
        }

        var innerEditorValue = new ContentPropertyData(envelope.Value, inner.DataType.ConfigurationObject)
        {
            ContentKey = editorValue.ContentKey,
            PropertyTypeKey = editorValue.PropertyTypeKey,
        };
        object? stored = inner.Editor.FromEditor(innerEditorValue, ReadStored(currentValue).Value);

        return Json.Serialize(envelope with { Value = inner.Editor.ValueType.InvariantEquals(ValueTypes.Json) ? AsJson(stored) : stored, DataType = inner.DataType.Key });
    }

    public override object? ToEditor(IProperty property, string? culture = null, string? segment = null)
    {
        IDataType? outer = _dataTypeService.GetAsync(property.PropertyType.DataTypeKey).GetAwaiter().GetResult();
        (bool hasValue, object? storedInner) = ReadStored(property.GetValue(culture, segment));
        if (InnerFor(outer?.ConfigurationObject) is not { } inner)
        {
            // No wrapped editor to ask, so send what's stored, with objects and arrays as JSON rather
            // than a string of JSON, so saving it back doesn't change its shape.
            return new Dictionary<string, object?> { ["hasValue"] = hasValue, ["value"] = AsJson(storedInner) };
        }

        // The inner editor reads its value from a property, so give it one holding just the inner value.
        var innerProperty = new Property(new PropertyType(_shortStringHelper, inner.DataType, property.Alias)
        {
            Variations = property.PropertyType.Variations,
        });
        try
        {
            innerProperty.SetValue(storedInner, culture, segment);
        }
        catch (InvalidOperationException)
        {
            // Saved under a different wrapped Data Type, and doesn't fit this one's storage type (see
            // README "Changing the wrapped Data Type"), so the inner editor gets no value.
        }

        return new Dictionary<string, object?>
        {
            ["hasValue"] = hasValue,
            ["value"] = inner.Editor.ToEditor(innerProperty, culture, segment),
        };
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
        Envelope<object> envelope = ReadEditorValue(value);
        innerValue = envelope.Value;
        return envelope.HasValue;
    }

    private static (string? Text, string ValueType) AsText(object? innerValue) => innerValue switch
    {
        null => (null, ValueTypes.String),
        string or IConvertible => (Convert.ToString(innerValue, CultureInfo.InvariantCulture), ValueTypes.String),
        _ => (Json.Serialize(innerValue), ValueTypes.Json),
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

            var atValue = new NestedJsonPathValidationResults("value");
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

    /// <summary>The envelope sent by the editor. Callers that don't know about Optionality (e.g. an
    /// import, or the API with a plain value) send the wrapped editor's value on its own: treat it as
    /// set, as for values saved before the switch.</summary>
    private static Envelope<object> ReadEditorValue(object? value) =>
        Read<object>(value) ?? new(IsSet(value), value);

    /// <summary>The stored inner value as the wrapped editor would read it from the database: JSON
    /// text for objects and arrays, otherwise a scalar. A value that isn't an envelope was saved before
    /// the switch to Optionality, so it's the inner value itself.</summary>
    internal static (bool HasValue, object? Value) ReadStored(object? stored) =>
        Read<JsonNode>(stored) is { } envelope
            ? (envelope.HasValue, envelope.Value is JsonValue scalar ? ReadScalar(scalar) : envelope.Value?.ToJsonString())
            : (IsSet(stored), stored);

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

    /// <summary>Whether a value saved without Optionality counts as set: anything but null or empty text.</summary>
    private static bool IsSet(object? value) => value switch
    {
        null => false,
        string text => !string.IsNullOrWhiteSpace(text),
        JsonValue json when json.GetValueKind() == JsonValueKind.String => !string.IsNullOrWhiteSpace(json.GetValue<string>()),
        JsonValue json => json.GetValueKind() != JsonValueKind.Null,
        _ => true,
    };

    /// <summary>JSON text for an object or array as JSON; anything else as it is. JSON-valued editors
    /// store JSON text; keeping it as JSON in the envelope (rather than a string of JSON) keeps the
    /// stored value readable and is what <see cref="OptionalityValueConverter"/> expects.</summary>
    private static object? AsJson(object? stored)
    {
        if (stored is string text && text.DetectIsJson())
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
