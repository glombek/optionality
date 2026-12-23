using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Editors;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.Validation;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalityDataValueEditorTests
{
    private static readonly Guid InnerKey = Guid.NewGuid();
    private static readonly Guid OuterKey = Guid.NewGuid();
    private static readonly Guid PickedKey = Guid.NewGuid();
    private static readonly OptionalityConfiguration Configuration = new() { InnerDataTypeKey = InnerKey };

    private readonly IShortStringHelper _shortStringHelper = Substitute.For<IShortStringHelper>();
    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();

    /// <summary>Umbraco's own serializer, which converts values the way the Management API does.</summary>
    private static readonly IJsonSerializer JsonSerializer = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());

    /// <summary>A wrapped editor that, like Umbraco's pickers, stores something other than what the
    /// editor sends (a UDI for a key) and reports what it picks as a reference.</summary>
    private sealed class PickerLikeEditor(IShortStringHelper shortStringHelper, string valueType)
        : DataValueEditor(shortStringHelper, Substitute.For<IJsonSerializer>(), Substitute.For<IIOHelper>(), new DataEditorAttribute("Test.Picker") { ValueType = valueType }),
            IDataValueReference, IDataValueTags
    {
        public object? LastCurrentValue { get; private set; }

        public object? LastEditorValue { get; private set; }

        /// <summary>Like an editor-specific validator (e.g. Numeric's min/max): rejects "bad".</summary>
        public sealed class RejectsBad : IValueValidator
        {
            public IEnumerable<ValidationResult> Validate(object? value, string? valueType, object? dataTypeConfiguration, PropertyValidationContext validationContext) =>
                Equals(value, "bad") ? [new ValidationResult("Not allowed", ["value"])] : [];
        }

        /// <summary>Like a Rich Text or True/False editor's own Mandatory rules, when set.</summary>
        public IValueRequiredValidator? OwnRequiredValidator { get; set; }

        public override IValueRequiredValidator RequiredValidator => OwnRequiredValidator ?? base.RequiredValidator;

        public ContentPropertyData? LastEditorData { get; private set; }

        public object? LastStoredValueForEditor { get; private set; }

        public IEnumerable<Guid> ElementTypeKeys { get; set; } = [];

        public override IEnumerable<Guid> ConfiguredElementTypeKeys() => ElementTypeKeys;

        public override object? FromEditor(ContentPropertyData editorValue, object? currentValue)
        {
            LastCurrentValue = currentValue;
            LastEditorValue = editorValue.Value;
            LastEditorData = editorValue;
            return editorValue.Value switch
            {
                string key => $"umb://document/{Guid.Parse(key):N}",
                JsonArray links => links.Select(l => new JsonObject { ["url"] = l!["url"]!.GetValue<string>(), ["udi"] = null }).Aggregate(new JsonArray(), (a, o) => { a.Add(o); return a; }).ToJsonString(),
                _ => editorValue.Value,
            };
        }

        public override object? ToEditor(IProperty property, string? culture = null, string? segment = null)
        {
            object? stored = LastStoredValueForEditor = property.GetValue(culture, segment);
            return stored switch
            {
                string udi when UdiParser.TryParse(udi, out GuidUdi? guidUdi) => guidUdi.Guid.ToString(),
                // Like Umbraco's JSON-valued editors, which read JSON text from the database.
                string json when ValueType == ValueTypes.Json && json.StartsWith('[') => JsonNode.Parse(json),
                _ => stored,
            };
        }

        public IEnumerable<UmbracoEntityReference> GetReferences(object? value) =>
            value is string udi && UdiParser.TryParse(udi, out Udi? parsed) ? [new UmbracoEntityReference(parsed)] : [];

        public IEnumerable<string> GetAutomaticRelationTypesAliases() => [Umbraco.Cms.Core.Constants.Conventions.RelationTypes.RelatedDocumentAlias];

        public IEnumerable<ITag> GetTags(object? value, object? dataTypeConfiguration, int? languageId) =>
            value is string text ? [new Tag { Text = text, Group = "test" }] : [];
    }

    private PickerLikeEditor _inner = null!;

    private OptionalityDataValueEditor CreateEditor(string innerValueType = ValueTypes.String)
    {
        _inner = new PickerLikeEditor(_shortStringHelper, innerValueType);
        _inner.Validators.Add(new PickerLikeEditor.RejectsBad());

        IDataEditor innerDataEditor = Substitute.For<IDataEditor>();
        innerDataEditor.GetValueEditor(Arg.Any<object?>()).Returns(_inner);
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Key.Returns(InnerKey);
        innerDataType.Editor.Returns(innerDataEditor);
        innerDataType.EditorAlias.Returns("Test.Picker");
        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);

        IDataType outerDataType = Substitute.For<IDataType>();
        outerDataType.Key.Returns(OuterKey);
        outerDataType.ConfigurationObject.Returns(Configuration);
        outerDataType.EditorAlias.Returns(Constants_.Alias);
        _dataTypeService.GetAsync(OuterKey).Returns(outerDataType);

        return new OptionalityDataValueEditor(
            _shortStringHelper,
            JsonSerializer,
            Substitute.For<IIOHelper>(),
            new DataEditorAttribute(Constants_.Alias) { ValueType = ValueTypes.Json },
            _dataTypeService);
    }

    private static class Constants_
    {
        public const string Alias = Umbraco.Community.Optionality.Constants.PropertyEditors.OptionalityAlias;
    }

    private static JsonObject Parse(object? stored) => JsonNode.Parse((string)stored!)!.AsObject();

    private static ContentPropertyData EditorValue(bool hasValue, JsonNode? value) =>
        new(new JsonObject { ["hasValue"] = hasValue, ["value"] = value }, Configuration);

    [Fact]
    public void FromEditor_StoresTheWrappedEditorsValueAndTheWrappedDataType()
    {
        var editor = CreateEditor();

        object? stored = editor.FromEditor(EditorValue(true, PickedKey.ToString()), null);

        JsonObject envelope = Parse(stored);
        Assert.True(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal($"umb://document/{PickedKey:N}", envelope["value"]!.GetValue<string>());
        Assert.Equal(InnerKey, envelope["dataType"]!.GetValue<Guid>());
    }

    [Fact]
    public void FromEditor_KeepsAnUnsetValueSoItCanBeRestored()
    {
        var editor = CreateEditor();

        JsonObject envelope = Parse(editor.FromEditor(EditorValue(false, PickedKey.ToString()), null));

        Assert.False(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal($"umb://document/{PickedKey:N}", envelope["value"]!.GetValue<string>());
    }

    [Fact]
    public void FromEditor_JsonValuedEditors_StoreJsonRatherThanAStringOfJson()
    {
        var editor = CreateEditor(ValueTypes.Json);
        var links = new JsonArray(new JsonObject { ["url"] = "https://umbraco.com", ["name"] = "Umbraco" });

        JsonObject envelope = Parse(editor.FromEditor(EditorValue(true, links), null));

        JsonArray stored = Assert.IsType<JsonArray>(envelope["value"]);
        Assert.Equal("https://umbraco.com", stored[0]!["url"]!.GetValue<string>());
        Assert.False(stored[0]!.AsObject().ContainsKey("name"));
    }

    [Fact]
    public void FromEditor_PassesTheCurrentInnerValueToTheWrappedEditor()
    {
        var editor = CreateEditor();
        string current = """{"hasValue":true,"value":"umb://document/abc","dataType":"00000000-0000-0000-0000-000000000000"}""";

        editor.FromEditor(EditorValue(true, PickedKey.ToString()), current);

        Assert.Equal("umb://document/abc", _inner.LastCurrentValue);
    }

    [Fact]
    public void FromEditor_AcceptsTheEnvelopeAsText()
    {
        var editor = CreateEditor();
        var value = new ContentPropertyData($$"""{"hasValue":true,"value":"{{PickedKey}}"}""", Configuration);

        Assert.Equal($"umb://document/{PickedKey:N}", Parse(editor.FromEditor(value, null))["value"]!.GetValue<string>());
    }

    [Fact]
    public async Task ToEditor_GivesTheEditorTheWrappedEditorsValue()
    {
        var editor = CreateEditor();
        IDataType outer = (await _dataTypeService.GetAsync(OuterKey))!;
        var property = new Property(new PropertyType(_shortStringHelper, outer, "picker") { DataTypeKey = OuterKey });
        property.SetValue($$"""{"hasValue":true,"value":"umb://document/{{PickedKey:N}}","dataType":"{{InnerKey}}"}""");

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        Assert.Equal(true, value["hasValue"]);
        Assert.Equal(PickedKey.ToString(), value["value"]);
    }

    [Theory]
    [InlineData(ContentVariation.Segment, null)]
    [InlineData(ContentVariation.CultureAndSegment, "en-US")]
    public async Task ToEditor_GivesTheEditorTheSegmentsOwnValue(ContentVariation variations, string? culture)
    {
        var editor = CreateEditor();
        IDataType outer = (await _dataTypeService.GetAsync(OuterKey))!;
        var property = new Property(new PropertyType(_shortStringHelper, outer, "picker") { DataTypeKey = OuterKey, Variations = variations });
        Guid membersKey = Guid.NewGuid();
        property.SetValue($$"""{"hasValue":true,"value":"umb://document/{{PickedKey:N}}","dataType":"{{InnerKey}}"}""", culture);
        property.SetValue($$"""{"hasValue":false,"value":"umb://document/{{membersKey:N}}","dataType":"{{InnerKey}}"}""", culture, "members");

        var inDefault = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property, culture));
        var inMembers = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property, culture, "members"));
        var inCampaign = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property, culture, "campaign"));

        Assert.Equal(true, inDefault["hasValue"]);
        Assert.Equal(PickedKey.ToString(), inDefault["value"]);
        Assert.Equal(false, inMembers["hasValue"]);
        Assert.Equal(membersKey.ToString(), inMembers["value"]);
        // Nothing saved for the segment: the editor starts empty, rather than with the default segment's value.
        Assert.Equal(false, inCampaign["hasValue"]);
        Assert.Null(inCampaign["value"]);
    }

    [Fact]
    public void GetReferences_ComeFromTheWrappedEditor_OnlyWhenTheValueIsSet()
    {
        var editor = CreateEditor();
        string set = $$"""{"hasValue":true,"value":"umb://document/{{PickedKey:N}}","dataType":"{{InnerKey}}"}""";
        string unset = $$"""{"hasValue":false,"value":"umb://document/{{PickedKey:N}}","dataType":"{{InnerKey}}"}""";

        UmbracoEntityReference reference = Assert.Single(editor.GetReferences(set));
        Assert.Equal(PickedKey, ((GuidUdi)reference.Udi).Guid);
        Assert.Empty(editor.GetReferences(unset));
    }

    [Fact]
    public void GetReferences_WithoutARecordedDataType_FindsNone()
    {
        // Umbraco asks for references with no configuration, so a value that doesn't record its
        // wrapped Data Type (saved before this change, or written directly) can't be resolved.
        var editor = CreateEditor();

        Assert.Empty(editor.GetReferences($$"""{"hasValue":true,"value":"umb://document/{{PickedKey:N}}"}"""));
    }

    [Fact]
    public void GetTags_ComeFromTheWrappedEditor_OnlyWhenTheValueIsSet()
    {
        var editor = CreateEditor();

        Assert.Equal("blue", Assert.Single(editor.GetTags("""{"hasValue":true,"value":"blue"}""", Configuration, null)).Text);
        Assert.Empty(editor.GetTags("""{"hasValue":false,"value":"blue"}""", Configuration, null));
    }

    [Fact]
    public void WithoutAWrappedDataType_TheEditorsValueIsStoredAsIs()
    {
        var editor = CreateEditor();
        var value = new ContentPropertyData(new JsonObject { ["hasValue"] = true, ["value"] = "anything" }, new OptionalityConfiguration());

        JsonObject envelope = Parse(editor.FromEditor(value, null));

        Assert.Equal("anything", envelope["value"]!.GetValue<string>());
        Assert.False(envelope.ContainsKey("dataType"));
    }

    [Fact]
    public void FromEditor_NoValue_StoresNothing()
    {
        Assert.Null(CreateEditor().FromEditor(new ContentPropertyData(null, Configuration), null));
    }

    private static string Set(string value) => new JsonObject { ["hasValue"] = true, ["value"] = value }.ToJsonString();

    private static string Unset(string value) => new JsonObject { ["hasValue"] = false, ["value"] = value }.ToJsonString();

    private IEnumerable<ValidationResult> Validate(string value, bool required = false, string? format = null)
    {
        OptionalityDataValueEditor editor = CreateEditor();
        editor.ConfigurationObject = Configuration;
        return editor.Validate(JsonNode.Parse(value), required, format, PropertyValidationContext.Empty());
    }

    [Fact]
    public void Validate_RunsTheWrappedEditorsValidators_OnlyWhenSet()
    {
        Assert.Single(Validate(Set("bad")));
        Assert.Empty(Validate(Set("good")));
        Assert.Empty(Validate(Unset("bad")));
    }

    [Fact]
    public void Validate_Mandatory_AppliesToTheInnerValue_OnlyWhenSet()
    {
        Assert.Single(Validate(Set(""), required: true));
        Assert.Empty(Validate(Set("something"), required: true));
        // Not set is always valid: choosing "no value" is the point of Optionality.
        Assert.Empty(Validate(Unset(""), required: true));
    }

    [Fact]
    public void Validate_Regex_AppliesToTheInnerValue_OnlyWhenSet()
    {
        Assert.Single(Validate(Set("abc"), format: "^[0-9]+$"));
        Assert.Empty(Validate(Set("123"), format: "^[0-9]+$"));
        Assert.Empty(Validate(Unset("abc"), format: "^[0-9]+$"));
    }


    /// <summary>Rejects <c>false</c>, like True/False's Mandatory (which a generic check would pass).</summary>
    private sealed class RejectsFalse : IValueRequiredValidator
    {
        public IEnumerable<ValidationResult> ValidateRequired(object? value, string? valueType) =>
            value is false ? [new ValidationResult("Must be ticked", ["value"])] : [];
    }

    private IEnumerable<ValidationResult> ValidateNode(JsonNode? inner, bool required = false, string? format = null, string innerValueType = ValueTypes.String, object? configuration = null)
    {
        OptionalityDataValueEditor editor = CreateEditor(innerValueType);
        editor.ConfigurationObject = configuration ?? Configuration;
        return editor.Validate(new JsonObject { ["hasValue"] = true, ["value"] = inner }, required, format, PropertyValidationContext.Empty()).ToArray();
    }

    [Theory]
    [InlineData("bad", null, false)]
    [InlineData("good", null, true)]
    [InlineData("abc", "^[0-9]+$", false)]
    [InlineData("123", "^[0-9]+$", true)]
    public void Validate_APlainValue_IsCheckedAsSet(string value, string? format, bool valid)
    {
        OptionalityDataValueEditor editor = CreateEditor();
        editor.ConfigurationObject = Configuration;

        Assert.Equal(valid, !editor.Validate(value, false, format, PropertyValidationContext.Empty()).Any());
    }

    [Fact]
    public void Validate_Mandatory_APlainValue_UsesTheWrappedEditorsRules()
    {
        OptionalityDataValueEditor editor = CreateEditor();
        editor.ConfigurationObject = Configuration;
        _inner.OwnRequiredValidator = new RejectsFalse();

        Assert.Single(editor.Validate(false, true, null, PropertyValidationContext.Empty()));
        Assert.Empty(editor.Validate(true, true, null, PropertyValidationContext.Empty()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_Mandatory_AnEmptyPlainValue_IsNotSetSoIsValid(string? value)
    {
        OptionalityDataValueEditor editor = CreateEditor();
        editor.ConfigurationObject = Configuration;

        Assert.Empty(editor.Validate(value, true, "^[0-9]+$", PropertyValidationContext.Empty()));
    }

    [Fact]
    public void Validate_Regex_SetButEmpty_IsNotChecked()
    {
        // Like Umbraco, which only applies a regex to a value that isn't empty.
        Assert.Empty(Validate(Set(""), format: "^[0-9]+$"));
        Assert.Empty(Validate(Set("   "), format: "^[0-9]+$"));
        Assert.Empty(ValidateNode(null, format: "^[0-9]+$"));
    }

    [Fact]
    public void Validate_Mandatory_SetToNothing_IsInvalid()
    {
        Assert.Single(ValidateNode(null, required: true));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Validate_Mandatory_EmptyJson_IsInvalid_ForJsonValuedEditors(string json)
    {
        Assert.Single(ValidateNode(JsonNode.Parse(json), required: true, innerValueType: ValueTypes.Json));
        Assert.Empty(ValidateNode(JsonNode.Parse("[1]"), required: true, innerValueType: ValueTypes.Json));
    }

    [Fact]
    public void Validate_Mandatory_UsesTheWrappedEditorsOwnRules()
    {
        OptionalityDataValueEditor editor = CreateEditor();
        editor.ConfigurationObject = Configuration;
        _inner.OwnRequiredValidator = new RejectsFalse();

        ValidationResult result = Assert.Single(editor.Validate(new JsonObject { ["hasValue"] = true, ["value"] = false }, true, null, PropertyValidationContext.Empty()));
        Assert.Equal("Must be ticked", result.ErrorMessage);
        Assert.Empty(editor.Validate(new JsonObject { ["hasValue"] = true, ["value"] = true }, true, null, PropertyValidationContext.Empty()));
        Assert.Empty(editor.Validate(new JsonObject { ["hasValue"] = false, ["value"] = false }, true, null, PropertyValidationContext.Empty()));
    }

    [Fact]
    public void Validate_WithoutAWrappedDataType_UsesUmbracosOwnRules()
    {
        var unconfigured = new OptionalityConfiguration();

        Assert.Single(ValidateNode("", required: true, configuration: unconfigured));
        Assert.Empty(ValidateNode("something", required: true, configuration: unconfigured));
        Assert.Single(ValidateNode("abc", format: "^[0-9]+$", configuration: unconfigured));
        Assert.Empty(ValidateNode("", format: "^[0-9]+$", configuration: unconfigured));
    }

    /// <summary>A wrapped editor's validation of part of its value, like a Block List's for one block.</summary>
    private sealed class RejectsFirstBlock : IValueValidator
    {
        public IEnumerable<ValidationResult> Validate(object? value, string? valueType, object? dataTypeConfiguration, PropertyValidationContext validationContext)
        {
            if (!Equals(value, "blocks"))
            {
                yield break;
            }

            var block = new NestedJsonPathValidationResults("contentData[0].values[0].value");
            block.ValidationResults.Add(new ValidationResult("Block value required", ["value"]));
            var all = new NestedValidationResults();
            all.ValidationResults.Add(block);
            yield return all;
        }
    }

    [Fact]
    public void Validate_PathsInTheWrappedValue_AreUnderValue()
    {
        OptionalityDataValueEditor editor = CreateEditor();
        editor.ConfigurationObject = Configuration;
        _inner.Validators.Add(new RejectsFirstBlock());

        ValidationResult result = Assert.Single(editor.Validate(Set("blocks"), false, null, PropertyValidationContext.Empty()));

        Assert.Equal([(".value.contentData[0].values[0].value", "Block value required")], JsonPaths(result));
    }

    [Fact]
    public void UnderValue_LeavesResultsWithoutPathsAsTheyAre()
    {
        var plain = new ValidationResult("Plain");

        Assert.Same(plain, Assert.Single(OptionalityDataValueEditor.UnderValue([plain])));
    }

    /// <summary>The JSON paths Umbraco reports for a property's validation result (as its
    /// ContentValidationService does: the nested results' paths, joined with dots).</summary>
    private static List<(string Path, string Message)> JsonPaths(ValidationResult result)
    {
        var found = new List<(string, string)>();
        void Walk(ValidationResult current, string path)
        {
            if (current is not INestedValidationResults nested)
            {
                return;
            }

            if (current is IJsonPathValidationResult withPath)
            {
                path = $"{path}.{withPath.JsonPath}";
            }

            foreach (ValidationResult child in nested.ValidationResults)
            {
                if (!string.IsNullOrWhiteSpace(child.ErrorMessage))
                {
                    found.Add((path, child.ErrorMessage));
                }

                Walk(child, path);
            }
        }

        Assert.IsAssignableFrom<INestedValidationResults>(result);
        foreach (ValidationResult child in ((INestedValidationResults)result).ValidationResults)
        {
            Walk(child, string.Empty);
        }

        return found;
    }

    [Theory]
    [InlineData("Some text", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("[\"umb://document/abc\"]", true)]
    [InlineData("{\"markup\":\"<p>Hi</p>\"}", true)]
    public void ReadStored_AValueSavedBeforeSwitchingToOptionality_IsReadAsIs(string stored, bool expectedHasValue)
    {
        (bool hasValue, object? value) = OptionalityDataValueEditor.ReadStored(stored);

        Assert.Equal(expectedHasValue, hasValue);
        Assert.Equal(stored, value);
    }

    [Fact]
    public void ReadStored_ScalarsSavedBeforeSwitching_AreSet()
    {
        Assert.Equal((true, (object?)42), OptionalityDataValueEditor.ReadStored(42));
        Assert.Equal((true, (object?)1.5m), OptionalityDataValueEditor.ReadStored(1.5m));
        Assert.Equal((false, (object?)null), OptionalityDataValueEditor.ReadStored(null));
    }

    [Fact]
    public void ReadStored_AnEnvelope_IsStillReadAsAnEnvelope()
    {
        Assert.Equal((false, (object?)"draft"), OptionalityDataValueEditor.ReadStored("""{"hasValue":false,"value":"draft"}"""));
        Assert.Equal((true, (object?)"[1,2]"), OptionalityDataValueEditor.ReadStored("""{"hasValue":true,"value":[1,2]}"""));
    }

    [Fact]
    public async Task ToEditor_AValueSavedBeforeSwitching_IsShownAsSet()
    {
        var editor = CreateEditor();
        IDataType outer = (await _dataTypeService.GetAsync(OuterKey))!;
        var property = new Property(new PropertyType(_shortStringHelper, outer, "picker") { DataTypeKey = OuterKey });
        property.SetValue($"umb://document/{PickedKey:N}");

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        Assert.Equal(true, value["hasValue"]);
        Assert.Equal(PickedKey.ToString(), value["value"]);
    }

    [Fact]
    public void FromEditor_APlainValue_IsStoredAsSet()
    {
        var editor = CreateEditor();

        JsonObject envelope = Parse(editor.FromEditor(new ContentPropertyData(PickedKey.ToString(), Configuration), null));

        Assert.True(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal($"umb://document/{PickedKey:N}", envelope["value"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("42", typeof(int))]
    [InlineData("5000000000", typeof(long))]
    [InlineData("1.5", typeof(double))]
    [InlineData("1e30", typeof(double))]
    [InlineData("-1e300", typeof(double))]
    public void FromEditor_NumbersReachTheWrappedEditorAsTheManagementApiWouldSendThem(string json, Type expected)
    {
        var editor = CreateEditor();
        var value = new ContentPropertyData(new JsonObject { ["hasValue"] = true, ["value"] = JsonNode.Parse(json) }, Configuration);

        editor.FromEditor(value, null);

        Assert.IsType(expected, _inner.LastEditorValue);
    }

    [Fact]
    public void FromEditor_ArraysReachTheWrappedEditorAsTheManagementApiWouldSendThem()
    {
        var editor = CreateEditor();
        var value = new ContentPropertyData(new JsonObject { ["hasValue"] = true, ["value"] = new JsonArray("a", "b") }, Configuration);

        editor.FromEditor(value, null);

        Assert.Equal(["a", "b"], Assert.IsType<List<string>>(_inner.LastEditorValue));
    }

    [Fact]
    public void FromEditor_PassesTheContentAndPropertyTypeKeysOnToTheWrappedEditor()
    {
        var editor = CreateEditor();
        Guid contentKey = Guid.NewGuid();
        Guid propertyTypeKey = Guid.NewGuid();
        var value = new ContentPropertyData(new JsonObject { ["hasValue"] = true, ["value"] = PickedKey.ToString() }, Configuration)
        {
            ContentKey = contentKey,
            PropertyTypeKey = propertyTypeKey,
        };

        editor.FromEditor(value, null);

        Assert.Equal(contentKey, _inner.LastEditorData!.ContentKey);
        Assert.Equal(propertyTypeKey, _inner.LastEditorData.PropertyTypeKey);
    }

    [Fact]
    public void FromEditor_UnsetWithNoValue_StoresAnEmptyEnvelope()
    {
        var editor = CreateEditor();

        JsonObject envelope = Parse(editor.FromEditor(EditorValue(false, null), null));

        Assert.False(envelope["hasValue"]!.GetValue<bool>());
        Assert.True(envelope.ContainsKey("value"));
        Assert.Null(envelope["value"]);
    }

    private async Task<Property> StoredPropertyAsync(string stored, Guid dataTypeKey)
    {
        IDataType dataType = (await _dataTypeService.GetAsync(dataTypeKey))!;
        var property = new Property(new PropertyType(_shortStringHelper, dataType, "optional") { DataTypeKey = dataTypeKey });
        property.SetValue(stored);
        return property;
    }

    [Fact]
    public async Task ToEditor_UnsetWithNoValue_GivesTheEditorNoValue()
    {
        var editor = CreateEditor();
        Property property = await StoredPropertyAsync("""{"hasValue":false,"value":null}""", OuterKey);

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        Assert.Equal(false, value["hasValue"]);
        Assert.Null(value["value"]);
    }

    [Theory]
    [InlineData(ValueStorageType.Integer, true)]
    [InlineData(ValueStorageType.Integer, false)]
    [InlineData(ValueStorageType.Decimal, true)]
    [InlineData(ValueStorageType.Date, true)]
    public async Task ToEditor_AValueTheWrappedDataTypeCantStore_GivesTheEditorNoValue(ValueStorageType storageType, bool hasValue)
    {
        var editor = CreateEditor();
        IDataType innerDataType = (await _dataTypeService.GetAsync(InnerKey))!;
        innerDataType.DatabaseType.Returns(storageType);
        Property property = await StoredPropertyAsync(hasValue ? Set("abc") : Unset("abc"), OuterKey);

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        Assert.Equal(hasValue, value["hasValue"]);
        Assert.Null(value["value"]);
    }

    [Fact]
    public async Task ToEditor_JsonValuedEditors_GetTheirValueAsTheJsonTextTheyStore()
    {
        var editor = CreateEditor(ValueTypes.Json);
        Property property = await StoredPropertyAsync(
            $$"""{"hasValue":true,"value":[{"url":"https://umbraco.com","udi":null}],"dataType":"{{InnerKey}}"}""",
            OuterKey);

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        // The wrapped editor reads JSON text, as it would from the database, and its result is passed on.
        string text = Assert.IsType<string>(_inner.LastStoredValueForEditor);
        Assert.Equal("https://umbraco.com", JsonNode.Parse(text)![0]!["url"]!.GetValue<string>());
        JsonArray links = Assert.IsType<JsonArray>(value["value"]);
        Assert.Equal("https://umbraco.com", links[0]!["url"]!.GetValue<string>());
    }

    [Fact]
    public async Task ToEditor_WithoutAWrappedDataType_GivesJsonValuesAsJson()
    {
        var editor = CreateEditor();
        Guid unconfiguredKey = Guid.NewGuid();
        IDataType unconfigured = Substitute.For<IDataType>();
        unconfigured.Key.Returns(unconfiguredKey);
        unconfigured.ConfigurationObject.Returns(new OptionalityConfiguration());
        _dataTypeService.GetAsync(unconfiguredKey).Returns(unconfigured);
        Property property = await StoredPropertyAsync("""{"hasValue":true,"value":{"markup":"<p>Hi</p>","blocks":null}}""", unconfiguredKey);

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        // An object, not a string of JSON, so saving it back doesn't change its shape.
        JsonObject inner = Assert.IsType<JsonObject>(value["value"]);
        Assert.Equal("<p>Hi</p>", inner["markup"]!.GetValue<string>());
        Assert.Equal(true, value["hasValue"]);
    }

    [Fact]
    public void ToEditor_WithoutAWrappedDataType_AndNothingStored_GivesAnEmptyEnvelope()
    {
        var editor = CreateEditor();
        Guid unconfiguredKey = Guid.NewGuid();
        IDataType unconfigured = Substitute.For<IDataType>();
        unconfigured.Key.Returns(unconfiguredKey);
        unconfigured.ConfigurationObject.Returns(new OptionalityConfiguration());
        _dataTypeService.GetAsync(unconfiguredKey).Returns(unconfigured);
        var property = new Property(new PropertyType(_shortStringHelper, unconfigured, "optional") { DataTypeKey = unconfiguredKey });

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        Assert.Equal(false, value["hasValue"]);
        Assert.True(value.ContainsKey("value"));
        Assert.Null(value["value"]);
    }

    [Fact]
    public async Task StoredDecimals_ReachADecimalValuedWrappedEditorWithoutLosingPrecision()
    {
        var editor = CreateEditor(ValueTypes.Decimal);
        IDataType innerDataType = (await _dataTypeService.GetAsync(InnerKey))!;
        innerDataType.DatabaseType.Returns(ValueStorageType.Decimal);
        string stored = $$"""{"hasValue":true,"value":12345678901234.5678,"dataType":"{{InnerKey}}"}""";
        Property property = await StoredPropertyAsync(stored, OuterKey);

        editor.ToEditor(property);
        editor.FromEditor(EditorValue(true, JsonValue.Create(1m)), stored);

        Assert.Equal(12345678901234.5678m, Assert.IsType<decimal>(_inner.LastStoredValueForEditor));
        Assert.Equal(12345678901234.5678m, Assert.IsType<decimal>(_inner.LastCurrentValue));
    }

    [Theory]
    [InlineData("42", typeof(int))]
    [InlineData("5000000000", typeof(long))]
    [InlineData("1.5", typeof(decimal))]
    [InlineData("1e30", typeof(double))]
    [InlineData("\"text\"", typeof(string))]
    public void StoredScalars_ReachTheWrappedEditorAsPreciselyAsTheyWereStored(string json, Type expected)
    {
        var editor = CreateEditor();

        editor.FromEditor(EditorValue(true, PickedKey.ToString()), $$"""{"hasValue":true,"value":{{json}}}""");

        Assert.IsType(expected, _inner.LastCurrentValue);
    }

    [Fact]
    public void GetAutomaticRelationTypesAliases_ComeFromTheWrappedEditor_WhenTheConfigurationIsKnown()
    {
        var editor = CreateEditor();
        Assert.Empty(editor.GetAutomaticRelationTypesAliases());

        editor.ConfigurationObject = Configuration;

        Assert.Equal(
            [Umbraco.Cms.Core.Constants.Conventions.RelationTypes.RelatedDocumentAlias],
            editor.GetAutomaticRelationTypesAliases());
    }

    [Fact]
    public void ConfiguredElementTypeKeys_ComeFromTheWrappedEditor()
    {
        var editor = CreateEditor();
        Guid elementTypeKey = Guid.NewGuid();
        _inner.ElementTypeKeys = [elementTypeKey];
        editor.ConfigurationObject = Configuration;

        Assert.Equal([elementTypeKey], editor.ConfiguredElementTypeKeys());
    }

    [Fact]
    public void ConfiguredElementTypeKeys_WithoutAWrappedDataType_AreEmpty()
    {
        var editor = CreateEditor();
        editor.ConfigurationObject = new OptionalityConfiguration();

        Assert.Empty(editor.ConfiguredElementTypeKeys());
    }

    [Fact]
    public async Task WithUmbracosContentPicker_KeysAreStoredAsUdisAndReportedAsReferences()
    {
        var editor = CreateEditor();
        // Umbraco's value editor is internal, so it's made by the real property editor, through a
        // factory that builds it the way Umbraco's does (from services plus the given arguments).
        IServiceProvider services = new ServiceCollection()
            .AddSingleton(_shortStringHelper)
            .AddSingleton(JsonSerializer)
            .AddSingleton(Substitute.For<IIOHelper>())
            // Umbraco 18.4's value editor also asks for these, for its allowed types validator.
            .AddSingleton(Substitute.For<Umbraco.Cms.Core.Scoping.ICoreScopeProvider>())
            .AddSingleton(Substitute.For<IContentService>())
            .AddSingleton(Substitute.For<ILocalizedTextService>())
            .BuildServiceProvider();
        var contentPickerEditor = new ContentPickerPropertyEditor(new ActivatorDataValueEditorFactory(services), Substitute.For<IIOHelper>());
        IDataValueEditor contentPicker = contentPickerEditor.GetValueEditor();
        IDataType innerDataType = (await _dataTypeService.GetAsync(InnerKey))!;
        innerDataType.Editor!.GetValueEditor(Arg.Any<object?>()).Returns(contentPicker);

        string stored = (string)editor.FromEditor(EditorValue(true, PickedKey.ToString()), null)!;

        var udi = new GuidUdi(Umbraco.Cms.Core.Constants.UdiEntityType.Document, PickedKey);
        Assert.Equal(udi.ToString(), Parse(stored)["value"]!.GetValue<string>());
        Assert.Equal(udi, Assert.Single(editor.GetReferences(stored)).Udi);

        Property property = await StoredPropertyAsync(stored, OuterKey);
        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));
        Assert.Equal(PickedKey, Guid.Parse(value["value"]!.ToString()!));
    }

    [Fact]
    public async Task ToEditor_WithoutAWrappedDataType_AValueSavedBeforeSwitching_IsSentAsItIs()
    {
        var editor = CreateEditor();
        Guid unconfiguredKey = Guid.NewGuid();
        IDataType unconfigured = Substitute.For<IDataType>();
        unconfigured.Key.Returns(unconfiguredKey);
        unconfigured.ConfigurationObject.Returns(new OptionalityConfiguration());
        _dataTypeService.GetAsync(unconfiguredKey).Returns(unconfigured);
        Property property = await StoredPropertyAsync("Some text", unconfiguredKey);

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        Assert.Equal(true, value["hasValue"]);
        Assert.Equal("Some text", value["value"]);
    }

    [Theory]
    [InlineData("[1,2]", typeof(JsonArray))]
    [InlineData("""{"markup":"<p>Hi</p>"}""", typeof(JsonObject))]
    [InlineData("[not json", typeof(string))]
    [InlineData("{ also not json }", typeof(string))]
    public async Task ToEditor_WithoutAWrappedDataType_JsonSavedBeforeSwitching_IsSentAsJson(string stored, Type expected)
    {
        var editor = CreateEditor();
        Guid unconfiguredKey = Guid.NewGuid();
        IDataType unconfigured = Substitute.For<IDataType>();
        unconfigured.Key.Returns(unconfiguredKey);
        unconfigured.ConfigurationObject.Returns(new OptionalityConfiguration());
        _dataTypeService.GetAsync(unconfiguredKey).Returns(unconfigured);
        Property property = await StoredPropertyAsync(stored, unconfiguredKey);

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        // Objects and arrays as JSON, not as a string of JSON, so saving it back doesn't change its shape.
        Assert.Equal(true, value["hasValue"]);
        Assert.IsType(expected, value["value"]);
        if (value["value"] is JsonNode node)
        {
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(stored), node));
        }
        else
        {
            Assert.Equal(stored, value["value"]);
        }
    }

    private sealed class ActivatorDataValueEditorFactory(IServiceProvider services) : IDataValueEditorFactory
    {
        public TDataValueEditor Create<TDataValueEditor>(params object[] args)
            where TDataValueEditor : class, IDataValueEditor =>
            ActivatorUtilities.CreateInstance<TDataValueEditor>(services, args);
    }
}
